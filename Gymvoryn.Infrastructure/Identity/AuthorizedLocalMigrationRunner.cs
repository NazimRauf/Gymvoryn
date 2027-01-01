using Npgsql;
using Gymvoryn.Backup;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>Explicit opt-in migration gate. It never starts an API host and never accepts the
/// runtime role as a migration credential. The caller supplies the real LocalDbContext migrator.</summary>
public static class AuthorizedLocalMigrationRunner
{
    public const string FullDatabaseBackupFormat = "postgres-custom-full-v1";
    private static readonly string[] RequiredFullDatabaseCategories =
    [
        "tenant_configuration", "branches", "members", "membership_packages", "membership_history",
        "financial_accounts", "invoices_payments_refunds_ledger", "cash_registers", "attendance",
        "device_registrations_mappings", "access_policies_schedules_permissions",
        "sync_outbox_inbox_checkpoints", "application_settings", "audit_history", "supported_media"
    ];

    internal static bool CoversCompleteLocalDatabase(Gymvoryn.Backup.Snapshot source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Owner.Boundary != Boundary.Installation || !source.Owner.Valid ||
            source.Format != FullDatabaseBackupFormat || source.Categories is not { Length: > 0 and <= 128 })
            return false;
        var categories = new HashSet<string>(source.Categories, StringComparer.Ordinal);
        return categories.Count == source.Categories.Length && RequiredFullDatabaseCategories.All(categories.Contains);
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
