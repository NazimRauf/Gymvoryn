namespace Gymvoryn.Application.Updates;

public enum UpdateLifecycleStatus
{
    Discovered, Staging, Staged, BackupVerifying, BackupVerified,
    ServicesStopping, ServicesStopped, Installing, HealthChecking,
    RollingBack, Completed, RolledBack, Failed
}

public sealed record AuthenticatedUpdateOffer(Guid OfferId, SignedUpdateManifest Manifest, Uri PackageUri,
    string AuthenticatedSource);
public sealed record VerifiedUpdatePackage(string Version, string Sha256, long Length, string ProtectedPath);
public sealed record VerifiedUpdateBackup(string BackupId, DateTimeOffset VerifiedAtUtc);
public sealed record VerifiedRollbackPackage(string Version, string Sha256, string ProtectedPath, string DatabaseSchemaFloor);

public sealed record UpdateLifecycleRecord(
    Guid OperationId,
    Guid OfferId,
    SignedUpdateManifest Manifest,
    Uri PackageUri,
    string CurrentVersion,
    string TargetVersion,
    string? PackageSha256,
    long? PackageLength,
    string? PackagePath,
    string? BackupId,
    string? PreviousPackageSha256,
    string? PreviousPackagePath,
    string? PreviousDatabaseSchemaFloor,
    string? FailureCode,
    UpdateLifecycleStatus Status,
    DateTimeOffset UpdatedAtUtc,
    int Revision,
    string? LeaseOwner,
    DateTimeOffset? LeaseUntilUtc);

/// <summary>
/// Production stores must durably persist records and atomically enforce unique operation ids,
/// lease ownership/expiry and revision compare-and-swap. This assembly intentionally supplies no
/// in-memory production implementation.
/// </summary>
public interface IUpdateLifecycleStore
{
    Task<UpdateLifecycleRecord?> GetAsync(Guid operationId, CancellationToken cancellationToken);
    Task<IReadOnlyList<UpdateLifecycleRecord>> GetResumableAsync(int maximum, CancellationToken cancellationToken);
    Task<IReadOnlyList<UpdateLifecycleRecord>> ListRecoverableAsync(int maximumCount,
        CancellationToken cancellationToken);
    Task<bool> TryCreateAsync(UpdateLifecycleRecord record, CancellationToken cancellationToken);
    Task<bool> TryAcquireLeaseAsync(Guid operationId, string workerId, DateTimeOffset nowUtc,
        TimeSpan duration, CancellationToken cancellationToken);
    Task<bool> TrySaveAsync(UpdateLifecycleRecord record, int expectedRevision, string workerId,
        CancellationToken cancellationToken);
    Task ReleaseLeaseAsync(Guid operationId, string workerId, CancellationToken cancellationToken);
}

public interface IAuthenticatedUpdateDiscovery
{
    /// <summary>Returns only an offer received over an authenticated update channel.</summary>
    Task<AuthenticatedUpdateOffer?> DiscoverAsync(CancellationToken cancellationToken);
}

public interface IVerifiedUpdatePackageStager
{
    Task<VerifiedUpdatePackage> StageAndVerifyAsync(Guid operationId, AuthenticatedUpdateOffer offer,
        CancellationToken cancellationToken);
    Task<VerifiedUpdatePackage?> RevalidateStagedAsync(UpdateLifecycleRecord record,
        CancellationToken cancellationToken);
}

public interface IVerifiedUpdateBackupGate
{
    Task<VerifiedUpdateBackup> CreateAndVerifyAsync(Guid operationId, CancellationToken cancellationToken);
}

public interface IUpdateServiceCoordinator
{
    /// <summary>Operations must be idempotent and safe to repeat after restart.</summary>
    Task StopAsync(CancellationToken cancellationToken);
    Task StartAsync(CancellationToken cancellationToken);
}

public interface IUpdateInstallerHandoff
{
    Task<VerifiedRollbackPackage?> CaptureVerifiedCurrentInstallerAsync(Guid operationId,
        CancellationToken cancellationToken);
    Task<VerifiedRollbackPackage?> RevalidateRollbackPackageAsync(UpdateLifecycleRecord record,
        CancellationToken cancellationToken);
    Task InstallVerifiedAsync(VerifiedUpdatePackage package, CancellationToken cancellationToken);
    /// <summary>Restores application files only. Database restore is intentionally not exposed.</summary>
    Task RollbackApplicationOnlyAsync(VerifiedRollbackPackage package, CancellationToken cancellationToken);
}

public interface IUpdateHealthCheck
{
    Task<bool> IsHealthyAsync(string expectedVersion, CancellationToken cancellationToken);
}

/// <summary>Fails closed unless the prior application can safely run against the current database schema.
/// This contract must never perform a database downgrade.</summary>
public interface IUpdateRollbackCompatibility
{
    Task<bool> CanRunPreviousApplicationAsync(VerifiedRollbackPackage package, CancellationToken cancellationToken);
}

public sealed record UpdateLifecycleResult(bool Accepted, string Code, UpdateLifecycleRecord? Record = null)
{
    public static UpdateLifecycleResult Reject(string code, UpdateLifecycleRecord? record = null) => new(false, code, record);
}

/// <summary>
/// Durable orchestration for an authenticated, signed application update. Hosts provide a durable
/// CAS store and qualified infrastructure. This coordinator never restores a database or launches
/// an executable directly; installer handoff receives only a package returned by a verifier.
/// </summary>
public sealed class UpdateLifecycle(
    IUpdateLifecycleStore store,
    IVerifiedUpdatePackageStager stager,
    IVerifiedUpdateBackupGate backup,
    IUpdateServiceCoordinator services,
    IUpdateInstallerHandoff installer,
    IUpdateHealthCheck health,
    IUpdateRollbackCompatibility rollbackCompatibility,
    TimeProvider clock)
{
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(5);

    public async Task<UpdateLifecycleResult> DiscoverAndApplyAsync(Guid operationId, string currentVersion,
        string workerId, IAuthenticatedUpdateDiscovery discovery, CancellationToken cancellationToken = default)
    {
        if (operationId == Guid.Empty || string.IsNullOrWhiteSpace(workerId))
            return UpdateLifecycleResult.Reject("invalid_worker_or_operation");
        ArgumentNullException.ThrowIfNull(discovery);
        var offer = await discovery.DiscoverAsync(cancellationToken).ConfigureAwait(false);
        if (offer is null) return UpdateLifecycleResult.Reject("no_update_available");
        if (!ValidOffer(offer)) return UpdateLifecycleResult.Reject("update_offer_invalid");
        if (!IsStrictVersion(currentVersion, out var current) || !IsStrictVersion(offer.Manifest.Version, out var target) ||
            target <= current)
            return UpdateLifecycleResult.Reject("downgrade_or_version_invalid");

        var record = new UpdateLifecycleRecord(operationId, offer.OfferId, offer.Manifest, offer.PackageUri,
            currentVersion, offer.Manifest.Version, null, null, null, null, null, null, null, null,
            UpdateLifecycleStatus.Discovered, clock.GetUtcNow(), 0, null, null);
        if (!await store.TryCreateAsync(record, cancellationToken).ConfigureAwait(false))
            return UpdateLifecycleResult.Reject("duplicate_operation");
        return await ResumeAsync(operationId, workerId, offer, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Resumes a durable operation after an expired lease. Pass a fresh authenticated offer while staging.</summary>
    public async Task<UpdateLifecycleResult> ResumeAsync(Guid operationId, string workerId,
        AuthenticatedUpdateOffer? authenticatedOffer = null, CancellationToken cancellationToken = default)
    {
        if (operationId == Guid.Empty || string.IsNullOrWhiteSpace(workerId))
            return UpdateLifecycleResult.Reject("invalid_worker_or_operation");
        var now = clock.GetUtcNow();
        if (!await store.TryAcquireLeaseAsync(operationId, workerId, now, LeaseDuration, cancellationToken).ConfigureAwait(false))
            return UpdateLifecycleResult.Reject("lease_unavailable", await store.GetAsync(operationId, cancellationToken).ConfigureAwait(false));

        try
        {
            var record = await store.GetAsync(operationId, cancellationToken).ConfigureAwait(false);
            if (record is null || record.LeaseOwner != workerId) return UpdateLifecycleResult.Reject("operation_missing");
            if (record.Status is UpdateLifecycleStatus.Completed or UpdateLifecycleStatus.RolledBack or UpdateLifecycleStatus.Failed)
                return UpdateLifecycleResult.Reject("operation_terminal", record);

            if (record.Status is UpdateLifecycleStatus.Discovered or UpdateLifecycleStatus.Staging)
            {
                if (!Matches(record, authenticatedOffer))
                    return await FailAsync(record, workerId, "authenticated_offer_required", cancellationToken).ConfigureAwait(false);
                if (record.Status == UpdateLifecycleStatus.Discovered)
                    record = await SaveAsync(record with { Status = UpdateLifecycleStatus.Staging }, workerId, cancellationToken).ConfigureAwait(false);
                var staged = await stager.StageAndVerifyAsync(operationId, authenticatedOffer!, cancellationToken).ConfigureAwait(false);
                if (staged.Version != record.TargetVersion || staged.Sha256 != record.Manifest.PackageSha256 ||
                    staged.Length != record.Manifest.PackageLength || string.IsNullOrWhiteSpace(staged.ProtectedPath))
                    return await FailAsync(record, workerId, "verified_package_mismatch", cancellationToken).ConfigureAwait(false);
                record = await SaveAsync(record with { PackageSha256 = staged.Sha256, PackageLength = staged.Length,
                    PackagePath = staged.ProtectedPath, Status = UpdateLifecycleStatus.Staged }, workerId, cancellationToken).ConfigureAwait(false);
            }

            if (record.Status is UpdateLifecycleStatus.Staged or UpdateLifecycleStatus.BackupVerifying)
            {
                if (record.Status == UpdateLifecycleStatus.Staged)
                    record = await SaveAsync(record with { Status = UpdateLifecycleStatus.BackupVerifying }, workerId, cancellationToken).ConfigureAwait(false);
                var point = await backup.CreateAndVerifyAsync(operationId, cancellationToken).ConfigureAwait(false);
                if (point.VerifiedAtUtc > clock.GetUtcNow() || string.IsNullOrWhiteSpace(point.BackupId))
                    return await FailAsync(record, workerId, "backup_not_verified", cancellationToken).ConfigureAwait(false);
                record = await SaveAsync(record with { BackupId = point.BackupId, Status = UpdateLifecycleStatus.BackupVerified },
                    workerId, cancellationToken).ConfigureAwait(false);
            }

            if (record.Status == UpdateLifecycleStatus.BackupVerified)
            {
                var previous = await installer.CaptureVerifiedCurrentInstallerAsync(operationId, cancellationToken).ConfigureAwait(false);
                if (previous is null || previous.Version != record.CurrentVersion || string.IsNullOrWhiteSpace(previous.Sha256) ||
                    string.IsNullOrWhiteSpace(previous.ProtectedPath) || string.IsNullOrWhiteSpace(previous.DatabaseSchemaFloor))
                    return await FailAsync(record, workerId, "verified_rollback_package_required", cancellationToken).ConfigureAwait(false);
                if (!await rollbackCompatibility.CanRunPreviousApplicationAsync(previous, cancellationToken).ConfigureAwait(false))
                    return await FailAsync(record, workerId, "unsafe_database_rollback_rejected", cancellationToken).ConfigureAwait(false);
                record = await SaveAsync(record with { PreviousPackageSha256 = previous.Sha256,
                    PreviousPackagePath = previous.ProtectedPath, PreviousDatabaseSchemaFloor = previous.DatabaseSchemaFloor,
                    Status = UpdateLifecycleStatus.ServicesStopping }, workerId, cancellationToken).ConfigureAwait(false);
            }

            if (record.Status == UpdateLifecycleStatus.ServicesStopping)
            {
                await services.StopAsync(cancellationToken).ConfigureAwait(false);
                record = await SaveAsync(record with { Status = UpdateLifecycleStatus.ServicesStopped }, workerId, cancellationToken).ConfigureAwait(false);
            }

            if (record.Status == UpdateLifecycleStatus.ServicesStopped)
            {
                var staged = await stager.RevalidateStagedAsync(record, cancellationToken).ConfigureAwait(false);
                if (staged is null || staged.Version != record.TargetVersion || staged.Sha256 != record.PackageSha256 ||
                    staged.Length != record.PackageLength || staged.ProtectedPath != record.PackagePath)
                    return await RecoverAsync(record, workerId, "staged_package_revalidation_failed", cancellationToken).ConfigureAwait(false);
                record = await SaveAsync(record with { Status = UpdateLifecycleStatus.Installing }, workerId, cancellationToken).ConfigureAwait(false);
                try
                {
                    await installer.InstallVerifiedAsync(staged, cancellationToken).ConfigureAwait(false);
                    record = await SaveAsync(record with { Status = UpdateLifecycleStatus.HealthChecking }, workerId, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return await RecoverAsync(record, workerId, "install_interrupted", CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    return await RecoverAsync(record, workerId, "install_failed", CancellationToken.None).ConfigureAwait(false);
                }
            }

            if (record.Status == UpdateLifecycleStatus.Installing)
            {
                // The process may have exited after installer handoff but before state persistence.
                if (await health.IsHealthyAsync(record.TargetVersion, cancellationToken).ConfigureAwait(false))
                    record = await SaveAsync(record with { Status = UpdateLifecycleStatus.HealthChecking }, workerId, cancellationToken).ConfigureAwait(false);
                else
                    return await RecoverAsync(record, workerId, "install_interrupted", cancellationToken).ConfigureAwait(false);
            }

            if (record.Status == UpdateLifecycleStatus.HealthChecking)
            {
                await services.StartAsync(cancellationToken).ConfigureAwait(false);
                if (!await health.IsHealthyAsync(record.TargetVersion, cancellationToken).ConfigureAwait(false))
                    return await RecoverAsync(record, workerId, "health_check_failed", CancellationToken.None).ConfigureAwait(false);
                record = await SaveAsync(record with { Status = UpdateLifecycleStatus.Completed }, workerId, cancellationToken).ConfigureAwait(false);
            }
            if (record.Status == UpdateLifecycleStatus.RollingBack)
                return await ContinueRollbackAsync(record, workerId, cancellationToken).ConfigureAwait(false);
            return record.Status == UpdateLifecycleStatus.Completed
                ? new(true, "update_completed", record)
                : UpdateLifecycleResult.Reject("update_requires_reconciliation", record);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return UpdateLifecycleResult.Reject("interrupted_operation_persisted", await store.GetAsync(operationId, CancellationToken.None).ConfigureAwait(false));
        }
        catch (Exception)
        {
            var record = await store.GetAsync(operationId, CancellationToken.None).ConfigureAwait(false);
            if (record is null) return UpdateLifecycleResult.Reject("update_dependency_failed");
            if (record.Status is UpdateLifecycleStatus.ServicesStopped or UpdateLifecycleStatus.Installing or
                UpdateLifecycleStatus.HealthChecking or UpdateLifecycleStatus.RollingBack)
            {
                try
                {
                    return record.Status == UpdateLifecycleStatus.RollingBack
                        ? await ContinueRollbackAsync(record, workerId, CancellationToken.None).ConfigureAwait(false)
                        : await RecoverAsync(record, workerId, "update_dependency_failed", CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    var latest = await store.GetAsync(operationId, CancellationToken.None).ConfigureAwait(false);
                    return latest is null ? UpdateLifecycleResult.Reject("update_recovery_failed") :
                        await FailAsync(latest, workerId, "update_recovery_failed_database_unchanged", CancellationToken.None).ConfigureAwait(false);
                }
            }
            if (record.Status == UpdateLifecycleStatus.ServicesStopping)
                return UpdateLifecycleResult.Reject("update_interrupted_service_stop_retryable", record);
            return await FailAsync(record, workerId, "update_dependency_failed", CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            await store.ReleaseLeaseAsync(operationId, workerId, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task<UpdateLifecycleResult> RecoverAsync(UpdateLifecycleRecord record, string workerId,
        string failureCode, CancellationToken cancellationToken)
    {
        var rollback = await installer.RevalidateRollbackPackageAsync(record, cancellationToken).ConfigureAwait(false);
        if (rollback is null || rollback.Version != record.CurrentVersion || rollback.Sha256 != record.PreviousPackageSha256 ||
            rollback.ProtectedPath != record.PreviousPackagePath || rollback.DatabaseSchemaFloor != record.PreviousDatabaseSchemaFloor ||
            !await rollbackCompatibility.CanRunPreviousApplicationAsync(rollback, cancellationToken).ConfigureAwait(false))
            return await FailAsync(record, workerId, "verified_rollback_unavailable_database_unchanged", CancellationToken.None).ConfigureAwait(false);
        record = await SaveAsync(record with { Status = UpdateLifecycleStatus.RollingBack, FailureCode = failureCode },
            workerId, CancellationToken.None).ConfigureAwait(false);
        return await ContinueRollbackAsync(record, workerId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<UpdateLifecycleResult> ContinueRollbackAsync(UpdateLifecycleRecord record, string workerId,
        CancellationToken cancellationToken)
    {
        var rollback = await installer.RevalidateRollbackPackageAsync(record, cancellationToken).ConfigureAwait(false);
        if (rollback is null || rollback.Version != record.CurrentVersion || rollback.Sha256 != record.PreviousPackageSha256 ||
            rollback.ProtectedPath != record.PreviousPackagePath || rollback.DatabaseSchemaFloor != record.PreviousDatabaseSchemaFloor ||
            !await rollbackCompatibility.CanRunPreviousApplicationAsync(rollback, cancellationToken).ConfigureAwait(false))
            return await FailAsync(record, workerId, "verified_rollback_unavailable_database_unchanged", CancellationToken.None).ConfigureAwait(false);
        try
        {
            await services.StopAsync(cancellationToken).ConfigureAwait(false);
            await installer.RollbackApplicationOnlyAsync(rollback, cancellationToken).ConfigureAwait(false);
            await services.StartAsync(cancellationToken).ConfigureAwait(false);
            if (!await health.IsHealthyAsync(record.CurrentVersion, cancellationToken).ConfigureAwait(false))
                return await FailAsync(record, workerId, "rollback_health_failed_database_unchanged", CancellationToken.None).ConfigureAwait(false);
            record = await SaveAsync(record with { Status = UpdateLifecycleStatus.RolledBack }, workerId, CancellationToken.None).ConfigureAwait(false);
            return UpdateLifecycleResult.Reject("update_rolled_back_database_unchanged", record);
        }
        catch (Exception)
        {
            return await FailAsync(record, workerId, "rollback_failed_database_unchanged", CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task<UpdateLifecycleResult> FailAsync(UpdateLifecycleRecord record, string workerId,
        string code, CancellationToken cancellationToken)
    {
        var failed = await SaveAsync(record with { Status = UpdateLifecycleStatus.Failed, FailureCode = code }, workerId,
            cancellationToken).ConfigureAwait(false);
        return UpdateLifecycleResult.Reject(code, failed);
    }

    private async Task<UpdateLifecycleRecord> SaveAsync(UpdateLifecycleRecord current, string workerId,
        CancellationToken cancellationToken)
    {
        var next = current with { UpdatedAtUtc = clock.GetUtcNow(), Revision = checked(current.Revision + 1) };
        if (!await store.TrySaveAsync(next, current.Revision, workerId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("Update lease or revision was lost.");
        return next;
    }

    private static bool ValidOffer(AuthenticatedUpdateOffer offer) =>
        offer.OfferId != Guid.Empty && !string.IsNullOrWhiteSpace(offer.AuthenticatedSource) &&
        offer.PackageUri.IsAbsoluteUri && offer.PackageUri.Scheme == Uri.UriSchemeHttps &&
        string.IsNullOrEmpty(offer.PackageUri.UserInfo) && string.IsNullOrEmpty(offer.PackageUri.Fragment);

    private static bool Matches(UpdateLifecycleRecord record, AuthenticatedUpdateOffer? offer) =>
        offer is not null && offer.OfferId == record.OfferId && offer.Manifest == record.Manifest &&
        offer.PackageUri == record.PackageUri && ValidOffer(offer);

    private static bool IsStrictVersion(string value, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(value) || value.Contains('-') ||
            !Version.TryParse(value, out var parsed) || parsed.Revision != -1 || parsed.Build < 0) return false;
        version = parsed;
        return true;
    }
}
