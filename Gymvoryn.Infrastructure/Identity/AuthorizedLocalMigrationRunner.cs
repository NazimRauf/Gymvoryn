using Npgsql;
using Gymvoryn.Backup;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>Explicit opt-in migration gate. It never starts an API host and never accepts the
/// runtime role as a migration credential. The caller supplies the real LocalDbContext migrator.</summary>
public static class AuthorizedLocalMigrationRunner
{
    public const string FullDatabaseBackupFormat = "postgres-custom-full-v1";
    internal static bool CoversCompleteLocalDatabase(Gymvoryn.Backup.Snapshot source)
    {
        return Gymvoryn.Backup.FullDatabaseContract.Covers(source);
    }

    /// <summary>
    /// Completes an authorized local migration. A database is allowed onto the no-backup
    /// path only after a successful catalog inspection proves it is empty. Any existing or
    /// ambiguous state first receives an encrypted installation-wide pre-upgrade backup;
    /// that artifact is then reopened and verified by RunWithVerifiedBackupAsync immediately
    /// before the migration delegate is invoked.
    /// </summary>
    public static async Task<Manifest?> RunForInstallationAsync(string? migrationConnection,
        bool ownerAuthorized, bool explicitConfirmation, ILocalDatabaseInspector inspector,
        Owner? owner, Func<Owner, CancellationToken, Task<IBackupSource>>? fullBackupSource, IBackupStorage? storage,
        IRecoveryKeys? recoveryKeys, Func<string, CancellationToken, Task> migrate,
        TimeProvider? clock = null, CancellationToken cancellationToken = default,
        Func<Guid, Manifest, CancellationToken, Task<RestoreVerificationEvidence>>? verifyRestorability = null)
    {
        ValidateRequest(migrationConnection, ownerAuthorized, explicitConfirmation, migrate);
        ArgumentNullException.ThrowIfNull(inspector);
        if (owner is not null && (!owner.Valid || owner.Boundary != Boundary.Installation))
            throw new InvalidOperationException("Migration must be bound to the authorized local installation.");

        var classification = await LocalDatabasePreflight.ClassifyAsync(inspector, cancellationToken)
            .ConfigureAwait(false);
        if (classification == LocalDatabaseClassification.FreshEmpty)
        {
            await migrate(migrationConnection!, cancellationToken).ConfigureAwait(false);
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (owner is null && inspector is ILocalInstallationOwnerResolver ownerResolver)
            owner = await ownerResolver.ReadBoundInstallationOwnerAsync(cancellationToken).ConfigureAwait(false);
        if (owner is null)
            throw new InvalidOperationException("An existing database requires a bound installation identity before backup or migration.");
        ArgumentNullException.ThrowIfNull(fullBackupSource);
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(recoveryKeys);
        var source = await fullBackupSource(owner, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Installation backup source is unavailable.");
        using var sourceLifetime = source as IDisposable;
        if (source.Description.Owner != owner || !Gymvoryn.Backup.FullDatabaseContract.Covers(source.Description))
            throw new InvalidOperationException("Existing customer data requires a complete installation-scoped backup; no migration was applied.");

        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var request = new Request(Guid.NewGuid(), Purpose.PreUpgrade, source.Description, now);
        Manifest published;
        if (storage is LocalStore localStore)
        {
            var runner = new BackupRunner(localStore, recoveryKeys, clock ?? TimeProvider.System);
            var queued = runner.Queue(request.Id, request.Purpose);
            if (queued.Stage != Stage.Queued)
                throw new InvalidOperationException("The pre-migration backup operation is already in a non-queueable state.");
            var completed = await runner.Tick(source, cancellationToken).ConfigureAwait(false);
            if (completed is not { Stage: Stage.Completed } || completed.Id != request.Id)
                throw new InvalidOperationException("Pre-migration backup execution did not complete; no migration was applied.");
            published = await localStore.Verify(request.Id, owner, recoveryKeys, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            published = await storage.Publish(request, source, recoveryKeys, _ => { }, cancellationToken)
                .ConfigureAwait(false);
        }
        if (published.Request.Id != request.Id || published.Status != "Encrypted" ||
            published.Request.Source != source.Description)
            throw new InvalidOperationException("Pre-migration backup publication was incomplete; no migration was applied.");

        if (verifyRestorability is null)
            throw new InvalidOperationException("Existing-database migration requires isolated restore verification of the exact encrypted backup; no migration was applied.");
        var migrationOperationId = Guid.NewGuid();
        var evidence = await verifyRestorability(migrationOperationId, published, cancellationToken).ConfigureAwait(false);
        var verifiedAt = (clock ?? TimeProvider.System).GetUtcNow();
        if (evidence is not { StagingChecksPassed: true } || evidence.MigrationOperationId != migrationOperationId ||
            evidence.BackupId != request.Id || evidence.Owner != owner || evidence.IsolatedStageId == Guid.Empty ||
            evidence.IsolatedStageId == owner.Installation || evidence.ArchiveSha256 != published.Sha256 ||
            evidence.VerifiedAt > verifiedAt || verifiedAt - evidence.VerifiedAt > TimeSpan.FromHours(4))
            throw new InvalidOperationException("Isolated restore evidence is stale or does not bind the exact backup, installation and migration operation; no migration was applied.");

        await RunWithVerifiedBackupAsync(migrationConnection, ownerAuthorized, explicitConfirmation,
            storage, request.Id, owner, recoveryKeys, migrate, clock, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return published;
    }

    internal static async Task RunAsync(string? migrationConnection, bool ownerAuthorized, bool explicitConfirmation,
        Func<string, CancellationToken, Task> migrate, CancellationToken cancellationToken = default)
    {
        ValidateRequest(migrationConnection, ownerAuthorized, explicitConfirmation, migrate);
        await migrate(migrationConnection!, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs a local migration only after the encrypted artifact is freshly verified
    /// for the exact installation owner. This gate never restores or mutates backup contents.</summary>
    public static async Task RunWithVerifiedBackupAsync(string? migrationConnection, bool ownerAuthorized,
        bool explicitConfirmation, IBackupStorage backupStorage, Guid backupId, Owner expectedOwner,
        IRecoveryKeys recoveryKeys, Func<string, CancellationToken, Task> migrate,
        TimeProvider? clock = null, TimeSpan? maximumBackupAge = null,
        CancellationToken cancellationToken = default)
    {
        ValidateRequest(migrationConnection, ownerAuthorized, explicitConfirmation, migrate);
        ArgumentNullException.ThrowIfNull(backupStorage);
        ArgumentNullException.ThrowIfNull(recoveryKeys);
        if (!expectedOwner.Valid || backupId == Guid.Empty)
            throw new InvalidOperationException("A valid scoped backup is required before local migration.");
        if (expectedOwner.Boundary != Boundary.Installation)
            throw new InvalidOperationException("Pre-migration backup must cover the complete authorized installation database.");

        var maxAge = maximumBackupAge ?? TimeSpan.FromHours(24);
        if (maxAge <= TimeSpan.Zero || maxAge > TimeSpan.FromDays(7))
            throw new ArgumentOutOfRangeException(nameof(maximumBackupAge), "Verified migration backup age must be between one tick and seven days.");

        cancellationToken.ThrowIfCancellationRequested();
        var verified = await backupStorage.Verify(backupId, expectedOwner, recoveryKeys, cancellationToken)
            .ConfigureAwait(false);
        if (verified.Request.Id != backupId || verified.Request.Source.Owner != expectedOwner ||
            verified.Request.Purpose is not (Purpose.PreUpgrade or Purpose.Safety) ||
            verified.Status != "Encrypted" || verified.Completed < verified.Request.Created ||
            !CoversCompleteLocalDatabase(verified.Request.Source))
            throw new InvalidOperationException("The pre-migration backup is not a verified, complete installation-scoped safety or pre-upgrade artifact.");

        var now = (clock ?? TimeProvider.System).GetUtcNow();
        if (verified.Request.Created > now || verified.Completed > now || now - verified.Completed > maxAge)
            throw new InvalidOperationException("The verified pre-migration backup is stale or has an invalid timestamp.");

        await migrate(migrationConnection!, cancellationToken).ConfigureAwait(false);
    }

    private static void ValidateRequest(string? migrationConnection, bool ownerAuthorized,
        bool explicitConfirmation, Func<string, CancellationToken, Task> migrate)
    {
        ArgumentNullException.ThrowIfNull(migrate);
        if (!ownerAuthorized || !explicitConfirmation)
            throw new InvalidOperationException("Local migration requires both owner authorization and explicit confirmation.");
        if (string.IsNullOrWhiteSpace(migrationConnection))
            throw new InvalidOperationException("Protected LocalSetup migration credentials are required.");
        var settings = new NpgsqlConnectionStringBuilder(migrationConnection);
        if (settings.Username != "gym_local_setup")
            throw new InvalidOperationException("Local migrations require the separate gym_local_setup credential; runtime gym_local is refused.");
        if (settings.NoResetOnClose || settings.Multiplexing || settings.IncludeErrorDetail || settings.LogParameters)
            throw new InvalidOperationException("Unsafe migration connection options are rejected.");
        if ((settings.Host is not ("localhost" or "127.0.0.1" or "::1") && settings.SslMode != SslMode.VerifyFull))
            throw new InvalidOperationException("Remote migration connections require verified TLS.");
    }
}
