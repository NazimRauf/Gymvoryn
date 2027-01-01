using Gymvoryn.Backup;
using Npgsql;
using System.Text.RegularExpressions;
using BackupManifest = Gymvoryn.Backup.Manifest;
using BackupOwner = Gymvoryn.Backup.Owner;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>Restricts local restore verification to the exact bound installation identity and
/// a non-production isolated database. Operator authorization is supplied by the explicitly
/// confirmed service-identity migration command.</summary>
public sealed class BoundInstallationRestoreAuthority(BackupOwner installation) : IRestoreAuthority
{
    public Task Demand(Guid actor, BackupOwner owner, Guid backup, Guid target, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!FullDatabaseContract.IsValidOwner(installation) || installation.Boundary != Boundary.Installation ||
            actor != installation.Installation || owner != installation || backup == Guid.Empty || target == Guid.Empty ||
            target == installation.Installation)
            throw new UnauthorizedAccessException("Restore verification is not authorized for this installation and isolated target.");
        return Task.CompletedTask;
    }
}

/// <summary>
/// Uses a protected, pre-provisioned, isolated PostgreSQL stage target to restore and verify a
/// local installation archive. It has no database cutover or production replacement operation.
/// </summary>
public sealed class LocalInstallationRestoreCoordinator(
    LocalStore store,
    IRecoveryKeys keys,
    IRestoreAuthority authority,
    LocalDeploymentConfiguration deployment,
    string serviceProfileDirectory)
{
    public async Task<RestoreVerificationEvidence> VerifyRestorabilityAsync(Guid actor, Guid migrationOperationId, Guid backupId,
        CancellationToken cancellationToken = default)
    {
        if (actor == Guid.Empty || migrationOperationId == Guid.Empty || backupId == Guid.Empty ||
            deployment.RecoveryStageDatabase is null || deployment.BackupDatabase is null ||
            deployment.PostgresToolsDirectory is null || deployment.PostgresToolSha256 is null)
            throw new InvalidOperationException("Protected isolated recovery-stage configuration is required.");

        var expectedOwner = store.OwnerScope;
        if (!FullDatabaseContract.IsValidOwner(expectedOwner))
            throw new InvalidDataException("Restore verification requires installation-bound storage.");
        var manifest = await store.Verify(backupId, expectedOwner, keys, cancellationToken).ConfigureAwait(false);
        if (manifest.Request.Purpose is not (Purpose.PreUpgrade or Purpose.Safety) ||
            !FullDatabaseContract.Covers(manifest.Request.Source) || manifest.Status != "Encrypted")
            throw new InvalidDataException("Only a verified complete installation safety backup can be restore-tested.");

        var measuredStageFreeBytes = await LocalInstallationRestoreStage.MeasureAvailableBytesAsync(
            deployment.RecoveryStageDatabase, cancellationToken).ConfigureAwait(false);
        var target = LocalInstallationRestoreStage.Create(deployment, serviceProfileDirectory, manifest,
            measuredStageFreeBytes, (archive, token) => LocalInstallationRestoreVerifier.VerifyAsync(
                deployment.RecoveryStageDatabase, archive, token));
        using (target)
        {
            var engine = new RestoreEngine(store, keys, authority);
            var result = await engine.StageAsync(actor, backupId, target, safety: null,
                ct: cancellationToken).ConfigureAwait(false);
            return new RestoreVerificationEvidence(migrationOperationId, backupId, expectedOwner,
                target.Describe().Id, manifest.Sha256, DateTimeOffset.UtcNow, result.StagingChecksPassed);
        }
    }
}

/// <summary>Owned credentials and disposable PostgreSQL tools bound to one configured stage DB.</summary>
public sealed class LocalInstallationRestoreStage : IIsolatedTarget, IDisposable
{
    private readonly TemporaryPostgresPassFile _passFile;
    private readonly PostgresStage _stage;

    private LocalInstallationRestoreStage(TemporaryPostgresPassFile passFile, PostgresStage stage)
    {
        _passFile = passFile;
        _stage = stage;
    }

    /// <summary>Measures free space on the PostgreSQL stage database's actual default-tablespace
    /// volume. Non-default tablespaces or unreadable server paths fail closed.</summary>
    public static async Task<long> MeasureAvailableBytesAsync(string protectedStageConnection,
        CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var settings = new NpgsqlConnectionStringBuilder(protectedStageConnection);
        if (settings.Username != "gym_recovery_stage" || settings.Host is not ("localhost" or "127.0.0.1" or "::1") ||
            settings.SslMode != SslMode.VerifyFull || !Regex.IsMatch(settings.Database ?? string.Empty,
                @"\Agym_stage_[a-f0-9]{32}\z") || settings.NoResetOnClose || settings.Multiplexing ||
            settings.IncludeErrorDetail || settings.LogParameters)
            throw new InvalidDataException("Stage capacity measurement requires the restricted verified local stage connection.");

        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using (var tablespace = new NpgsqlCommand("""
            SELECT d.dattablespace = t.oid
              FROM pg_catalog.pg_database d CROSS JOIN pg_catalog.pg_tablespace t
             WHERE d.datname=current_database() AND t.spcname='pg_default'
            """, connection) { CommandTimeout = 10 })
        {
            if (await tablespace.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not true)
                throw new InvalidDataException("Isolated restore staging requires PostgreSQL's default tablespace.");
        }
        await using var command = new NpgsqlCommand("SHOW data_directory", connection) { CommandTimeout = 10 };
        var raw = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        if (string.IsNullOrWhiteSpace(raw) || !Path.IsPathFullyQualified(raw) || !Directory.Exists(raw))
            throw new InvalidDataException("PostgreSQL did not report a measurable local data directory.");
        var full = Path.GetFullPath(raw);
        var root = Path.GetPathRoot(full);
        if (string.IsNullOrWhiteSpace(root)) throw new InvalidDataException("PostgreSQL data volume is unavailable.");
        for (var current = new DirectoryInfo(full); current is not null; current = current.Parent)
        {
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("PostgreSQL data directory traverses a reparse point; capacity cannot be trusted.");
            if (StringComparer.OrdinalIgnoreCase.Equals(current.FullName.TrimEnd(Path.DirectorySeparatorChar),
                    root.TrimEnd(Path.DirectorySeparatorChar))) break;
        }
        return new DriveInfo(root).AvailableFreeSpace;
    }

    public static LocalInstallationRestoreStage Create(LocalDeploymentConfiguration deployment,
        string serviceProfileDirectory, BackupManifest manifest, long measuredFreeBytes,
        Func<BackupManifest, CancellationToken, Task<bool>> verify)
    {
        ArgumentNullException.ThrowIfNull(deployment);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(verify);
        if (deployment.RecoveryStageDatabase is null || deployment.PostgresToolsDirectory is null ||
            deployment.PostgresToolSha256 is null || measuredFreeBytes < 0 ||
            !FullDatabaseContract.Covers(manifest.Request.Source))
            throw new InvalidOperationException("A complete archive and protected isolated recovery-stage connection are required.");

        var connection = new NpgsqlConnectionStringBuilder(deployment.RecoveryStageDatabase);
        var database = connection.Database ?? throw new InvalidDataException("Recovery stage database is required.");
        var suffix = database["gym_stage_".Length..];
        if (connection.Username != "gym_recovery_stage" ||
            connection.Host is not ("localhost" or "127.0.0.1" or "::1") ||
            connection.SslMode != SslMode.VerifyFull || suffix.Length != 32 ||
            !Guid.TryParseExact(suffix, "N", out var id) || id == Guid.Empty)
            throw new InvalidDataException("Recovery stage must be the single protected loopback gym_stage database.");

        var target = new RecoveryTarget(id, manifest.Request.Source, measuredFreeBytes,
            Isolated: true, Empty: true, ExistingSystem: false, NewComputer: false);
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Protected recovery credentials are provisioned for the Windows service profile.");
        var passFile = ProtectedLocalDeploymentConfigurationProvider.CreateTemporaryRecoveryStagePassFile(
            deployment, serviceProfileDirectory);
        try
        {
            var endpoint = new PgEndpoint(connection.Database, connection.Port, passFile.Path, Isolated: true);
            var tools = new PostgresTools(deployment.PostgresToolsDirectory,
                new Dictionary<string, string>(deployment.PostgresToolSha256, StringComparer.Ordinal),
                TimeSpan.FromHours(4));
            return new LocalInstallationRestoreStage(passFile,
                new PostgresStage(target, endpoint, tools, verify));
        }
        catch
        {
            passFile.Dispose();
            throw;
        }
    }

    public RecoveryTarget Describe() => _stage.Describe();
    public Task Import(Action<Stream, CancellationToken> copy, CancellationToken cancellationToken) =>
        _stage.Import(copy, cancellationToken);
    public Task<bool> Verify(BackupManifest archive, CancellationToken cancellationToken) =>
        _stage.Verify(archive, cancellationToken);
    public void Dispose() => _passFile.Dispose();
}

/// <summary>Validates ownership, migration identity, extension set and forced-RLS state after
/// pg_restore. The stage remains isolated and cannot become a production cutover target.</summary>
public static class LocalInstallationRestoreVerifier
{
    public static async Task<bool> VerifyAsync(string protectedStageConnection, BackupManifest archive,
        CancellationToken cancellationToken = default)
    {
        var settings = new NpgsqlConnectionStringBuilder(protectedStageConnection);
        if (settings.Username != "gym_recovery_stage" || settings.SslMode != SslMode.VerifyFull ||
            !Regex.IsMatch(settings.Database ?? string.Empty, @"\Agym_stage_[a-f0-9]{32}\z") ||
            settings.IncludeErrorDetail || settings.LogParameters || settings.NoResetOnClose || settings.Multiplexing)
            throw new InvalidDataException("Recovery verifier requires the protected isolated-stage identity.");
        if (!FullDatabaseContract.Covers(archive.Request.Source)) return false;

        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var inventory = new NpgsqlCommand("""
            SELECT current_database(),current_setting('server_version_num')::int/10000,
                   (SELECT count(*) FROM public.local_binding),
                   (SELECT b.tenant_id FROM public.local_binding b ORDER BY b.singleton LIMIT 1),
                   (SELECT b.installation_id FROM public.local_binding b ORDER BY b.singleton LIMIT 1),
                   (SELECT i."BranchId" FROM public.local_binding b JOIN public."Installations" i
                      ON i."Id"=b.installation_id AND i."TenantId"=b.tenant_id ORDER BY b.singleton LIMIT 1),
                   (SELECT "MigrationId" FROM public."__LocalHistory" ORDER BY "MigrationId" DESC LIMIT 1),
                   NOT EXISTS(SELECT FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
                       WHERE n.nspname='public' AND c.relrowsecurity AND NOT c.relforcerowsecurity),
                   EXISTS(SELECT FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
                       WHERE n.nspname='public' AND c.relrowsecurity),
                   (SELECT count(*) FROM pg_catalog.pg_policy p JOIN pg_catalog.pg_class c ON c.oid=p.polrelid
                       JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
                       WHERE n.nspname='public' AND p.polname='gymv_restore_' || substring(current_database() from 11)) =
                     (SELECT count(*) FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
                       WHERE n.nspname='public' AND c.relrowsecurity)
            """, connection) { CommandTimeout = 10 };
        await using var reader = await inventory.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return false;
        var source = archive.Request.Source;
        if (reader.GetString(0) != settings.Database || reader.GetInt32(1) != 17 || reader.GetInt64(2) != 1 ||
            reader.GetGuid(3) != source.Owner.Tenant || reader.GetGuid(4) != source.Owner.Installation ||
            reader.GetGuid(5) != source.Owner.Branch || reader.IsDBNull(6) || reader.GetString(6) != source.Schema ||
            !reader.GetBoolean(7) || !reader.GetBoolean(8) || !reader.GetBoolean(9)) return false;
        if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return false;
        await reader.DisposeAsync().ConfigureAwait(false);

        await using var extensionCommand = new NpgsqlCommand("""
            SELECT coalesce(array_agg(extname ORDER BY extname) FILTER(WHERE extname <> 'plpgsql'),ARRAY[]::text[])
              FROM pg_catalog.pg_extension
            """, connection) { CommandTimeout = 10 };
        var values = (string[]?)await extensionCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) ?? [];
        return values.SequenceEqual(source.Extensions, StringComparer.Ordinal);
    }
}
