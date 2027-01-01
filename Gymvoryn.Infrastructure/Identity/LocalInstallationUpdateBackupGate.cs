using System.Security.Cryptography;
using Gymvoryn.Application.Updates;
using Gymvoryn.Backup;
using BackupSnapshot = Gymvoryn.Backup.Snapshot;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>
/// Uses the installation's configured encrypted backup storage as the updater's pre-upgrade
/// gate. The operation id is also the backup id, making retry after worker restart idempotent.
/// </summary>
public sealed class LocalInstallationUpdateBackupGate(
    Func<Owner, IBackupStorage> storageFactory,
    IRecoveryKeys keys,
    Func<CancellationToken, Task<IBackupSource>> sourceFactory,
    TimeProvider clock) : IVerifiedUpdateBackupGate
{
    private static readonly TimeSpan MaximumBackupAge = TimeSpan.FromHours(24);

    public async Task<VerifiedUpdateBackup> CreateAndVerifyAsync(Guid operationId,
        CancellationToken cancellationToken)
    {
        if (operationId == Guid.Empty) throw new InvalidDataException("Update backup operation identity is invalid.");
        ArgumentNullException.ThrowIfNull(storageFactory);
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(sourceFactory);
        ArgumentNullException.ThrowIfNull(clock);

        var source = await sourceFactory(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Installation backup source is unavailable.");
        using var sourceLifetime = source as IDisposable;
        var description = source.Description;
        if (!FullDatabaseContract.Covers(description))
            throw new InvalidDataException("Update backup requires a complete installation-scoped PostgreSQL archive.");
        var storage = storageFactory(description.Owner)
            ?? throw new InvalidOperationException("Installation backup storage is unavailable.");

        Manifest? previouslyPublished = null;
        try
        {
            previouslyPublished = await storage.Verify(operationId, description.Owner, keys, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            // LocalStore's exact missing-artifact result permits safe idempotent creation.
            // Authentication, integrity, path, and ownership errors are not treated as absence.
        }

        if (previouslyPublished is not null)
            return ToVerified(previouslyPublished, operationId, description, clock.GetUtcNow());

        var created = clock.GetUtcNow();
        var request = new Request(operationId, Purpose.PreUpgrade, description, created);
        Manifest published;
        if (storage is LocalStore localStore)
        {
            var runner = new BackupRunner(localStore, keys, clock);
            var queued = runner.Queue(operationId, Purpose.PreUpgrade);
            if (queued.Stage != Stage.Queued)
                throw new InvalidOperationException("The update backup operation is already in a non-queueable state.");
            var completed = await runner.Tick(source, cancellationToken).ConfigureAwait(false);
            if (completed is not { Stage: Stage.Completed } || completed.Id != operationId)
                throw new InvalidOperationException("Update backup execution did not complete; update installation remains blocked.");
            published = await localStore.Verify(operationId, description.Owner, keys, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            published = await storage.Publish(request, source, keys, _ => { }, cancellationToken)
                .ConfigureAwait(false);
        }
        Validate(published, operationId, description, clock.GetUtcNow());

        // Re-open the published artifact through the storage verifier. A successful write
        // or file hash alone is not enough to permit update service shutdown.
        var verified = await storage.Verify(operationId, description.Owner, keys, cancellationToken)
            .ConfigureAwait(false);
        if (!SameContent(published, verified))
            throw new CryptographicException("Published update backup changed before verification.");
        return ToVerified(verified, operationId, description, clock.GetUtcNow());
    }

    private static VerifiedUpdateBackup ToVerified(Manifest manifest, Guid operationId, BackupSnapshot expected,
        DateTimeOffset now)
    {
        Validate(manifest, operationId, expected, now);
        return new VerifiedUpdateBackup(operationId.ToString("N"), manifest.Completed);
    }

    private static void Validate(Manifest manifest, Guid operationId, BackupSnapshot expected,
        DateTimeOffset now)
    {
        if (manifest is not { Version: 1, Status: "Encrypted" } ||
            manifest.Request is not { Purpose: Purpose.PreUpgrade } request ||
            request.Id != operationId || request.Source.Owner != expected.Owner ||
            !SameSnapshot(request.Source, expected) || request.Created > now || now - request.Created > MaximumBackupAge ||
            manifest.Completed < request.Created || manifest.Completed > now || now - manifest.Completed > MaximumBackupAge ||
            manifest.KeyId == Guid.Empty || manifest.PlainBytes <= 0 || manifest.FileBytes <= 0 ||
            !IsSha256(manifest.Sha256) || manifest.Cipher != "AES-256-GCM/HKDF-SHA256" ||
            !FullDatabaseContract.Covers(request.Source))
            throw new InvalidDataException("Update backup is not a fresh, complete, installation-scoped encrypted artifact.");
    }

    private static bool SameContent(Manifest left, Manifest right) =>
        left.Version == right.Version && left.Request.Id == right.Request.Id &&
        left.Request.Purpose == right.Request.Purpose && SameSnapshot(left.Request.Source, right.Request.Source) &&
        left.Request.Created == right.Request.Created && left.Completed == right.Completed &&
        left.KeyId == right.KeyId && left.Cipher == right.Cipher && left.PlainBytes == right.PlainBytes &&
        left.FileBytes == right.FileBytes && CryptographicOperations.FixedTimeEquals(
            Convert.FromHexString(left.Sha256), Convert.FromHexString(right.Sha256)) && left.Status == right.Status;

    private static bool SameSnapshot(BackupSnapshot left, BackupSnapshot right) =>
        left.Owner == right.Owner && left.App == right.App && left.Schema == right.Schema &&
        left.PgMajor == right.PgMajor && left.Format == right.Format &&
        left.Categories is not null && right.Categories is not null &&
        left.Categories.SequenceEqual(right.Categories, StringComparer.Ordinal) &&
        left.Extensions is not null && right.Extensions is not null &&
        left.Extensions.SequenceEqual(right.Extensions, StringComparer.Ordinal);

    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
