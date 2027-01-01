using System.Security.Cryptography;
using System.Text.Json;
using Gymvoryn.Application.Updates;
using Microsoft.AspNetCore.DataProtection;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>Explicit configuration for a single-host update journal. The directory must be provisioned
/// by an administrator for the service identity; this store never creates directories or changes ACLs.</summary>
public sealed record UpdateLifecycleFileStoreOptions(string DirectoryPath, int MaximumRecords = 5_000,
    int MaximumRecordBytes = 256 * 1024);

/// <summary>
/// Data-Protection authenticated, single-host durable update journal. A process-shared exclusive lock
/// serializes record operations; records are encrypted, bounded, written to a same-directory temporary
/// file and atomically replaced. Multi-host coordination is intentionally unsupported.
/// </summary>
public sealed class ProtectedFileUpdateLifecycleStore : IUpdateLifecycleStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string LockFileName = ".update-lifecycle.lock";
    private readonly string _directory;
    private readonly IDataProtector _protector;
    private readonly int _maximumRecords;
    private readonly int _maximumRecordBytes;

    public ProtectedFileUpdateLifecycleStore(UpdateLifecycleFileStoreOptions options, IDataProtector protector)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(protector);
        if (string.IsNullOrWhiteSpace(options.DirectoryPath) || !Path.IsPathFullyQualified(options.DirectoryPath) ||
            options.MaximumRecords is < 1 or > 50_000 || options.MaximumRecordBytes is < 4_096 or > 1_048_576)
            throw new ArgumentException("Update journal configuration is invalid.", nameof(options));
        _directory = Path.GetFullPath(options.DirectoryPath);
        _maximumRecords = options.MaximumRecords;
        _maximumRecordBytes = options.MaximumRecordBytes;
        _protector = protector;
        EnsureSafeDirectory();
    }

    public async Task<UpdateLifecycleRecord?> GetAsync(Guid operationId, CancellationToken cancellationToken)
    {
        ValidateId(operationId);
        await using var gate = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        return await ReadAsync(RecordPath(operationId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<UpdateLifecycleRecord>> GetResumableAsync(int maximum,
        CancellationToken cancellationToken)
    {
        if (maximum is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(maximum));
        await using var gate = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        var paths = Directory.EnumerateFiles(_directory, "*.update", SearchOption.TopDirectoryOnly)
            .Take(_maximumRecords + 1).ToArray();
        if (paths.Length > _maximumRecords)
            throw new InvalidOperationException("Update journal exceeds its configured record limit.");

        var records = new List<UpdateLifecycleRecord>(Math.Min(paths.Length, maximum));
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureNotReparsePoint(path);
            var record = await ReadAsync(path, cancellationToken).ConfigureAwait(false)
                ?? throw new CryptographicException("Update journal changed while it was being read.");
            if (record.Status is not (UpdateLifecycleStatus.Completed or UpdateLifecycleStatus.RolledBack or UpdateLifecycleStatus.Failed))
                records.Add(record);
        }
        return records.OrderBy(x => x.UpdatedAtUtc).ThenBy(x => x.OperationId).Take(maximum).ToArray();
    }

    public async Task<IReadOnlyList<UpdateLifecycleRecord>> ListRecoverableAsync(int maximumCount,
        CancellationToken cancellationToken)
    {
        if (maximumCount is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(maximumCount));
        await using var gate = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        var paths = Directory.EnumerateFiles(_directory, "*.update", SearchOption.TopDirectoryOnly)
            .Take(_maximumRecords + 1).ToArray();
        if (paths.Length > _maximumRecords)
            throw new InvalidOperationException("Update journal exceeds its configured record limit.");
        var records = new List<UpdateLifecycleRecord>(Math.Min(paths.Length, maximumCount));
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureNotReparsePoint(path);
            var record = await ReadAsync(path, cancellationToken).ConfigureAwait(false)
                ?? throw new CryptographicException("Update journal changed while it was being read.");
            if (record.Status is not (UpdateLifecycleStatus.Completed or UpdateLifecycleStatus.RolledBack or UpdateLifecycleStatus.Failed))
                records.Add(record);
        }
        return records.OrderBy(x => x.UpdatedAtUtc).ThenBy(x => x.OperationId)
            .Take(maximumCount).ToArray();
    }

    public async Task<bool> TryCreateAsync(UpdateLifecycleRecord record, CancellationToken cancellationToken)
    {
        ValidateRecord(record);
        await using var gate = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        var files = Directory.EnumerateFiles(_directory, "*.update", SearchOption.TopDirectoryOnly).Take(_maximumRecords + 1).ToArray();
        if (files.Length >= _maximumRecords) throw new InvalidOperationException("Update journal capacity reached.");
        if (File.Exists(RecordPath(record.OperationId))) return false;
        foreach (var file in files)
        {
            EnsureNotReparsePoint(file);
            var existing = await ReadAsync(file, cancellationToken).ConfigureAwait(false)
                ?? throw new CryptographicException("Update journal contains an unreadable record.");
            if (existing.OfferId == record.OfferId) return false;
        }
        await WriteAtomicAsync(record, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> TryAcquireLeaseAsync(Guid operationId, string workerId, DateTimeOffset nowUtc,
        TimeSpan duration, CancellationToken cancellationToken)
    {
        ValidateId(operationId);
        if (string.IsNullOrWhiteSpace(workerId) || workerId.Length > 128 || duration <= TimeSpan.Zero || duration > TimeSpan.FromMinutes(10))
            return false;
        await using var gate = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        var path = RecordPath(operationId);
        var record = await ReadAsync(path, cancellationToken).ConfigureAwait(false);
        // A lease is exclusive even for a repeated worker identifier. Re-entry under the
        // same id could otherwise let two in-flight requests execute one operation at once.
        if (record is null || record.LeaseUntilUtc is { } leaseUntil && leaseUntil > nowUtc)
            return false;
        await WriteAtomicAsync(record with { LeaseOwner = workerId, LeaseUntilUtc = nowUtc.Add(duration) }, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> TrySaveAsync(UpdateLifecycleRecord record, int expectedRevision, string workerId,
        CancellationToken cancellationToken)
    {
        ValidateRecord(record);
        if (string.IsNullOrWhiteSpace(workerId) || record.Revision != expectedRevision + 1) return false;
        await using var gate = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        var current = await ReadAsync(RecordPath(record.OperationId), cancellationToken).ConfigureAwait(false);
        if (current is null || current.Revision != expectedRevision || current.LeaseOwner != workerId ||
            current.LeaseUntilUtc is not { } leaseUntil || leaseUntil <= DateTimeOffset.UtcNow ||
            current.OfferId != record.OfferId || current.CurrentVersion != record.CurrentVersion)
            return false;
        await WriteAtomicAsync(record, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task ReleaseLeaseAsync(Guid operationId, string workerId, CancellationToken cancellationToken)
    {
        ValidateId(operationId);
        if (string.IsNullOrWhiteSpace(workerId)) return;
        await using var gate = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        var record = await ReadAsync(RecordPath(operationId), cancellationToken).ConfigureAwait(false);
        if (record?.LeaseOwner == workerId)
            await WriteAtomicAsync(record with { LeaseOwner = null, LeaseUntilUtc = null }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<UpdateLifecycleRecord?> ReadAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return null;
        EnsureNotReparsePoint(path);
        var length = new FileInfo(path).Length;
        if (length is <= 0 || length > _maximumRecordBytes + 64 * 1024L)
            throw new CryptographicException("Update journal record size is invalid.");
        var protectedBytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        try
        {
            var clear = _protector.Unprotect(protectedBytes);
            try
            {
                if (clear.Length > _maximumRecordBytes) throw new CryptographicException("Update journal record size is invalid.");
                var record = JsonSerializer.Deserialize<UpdateLifecycleRecord>(clear, Json);
                if (record is null || record.OperationId == Guid.Empty || path != RecordPath(record.OperationId))
                    throw new CryptographicException("Update journal record identity is invalid.");
                ValidateRecord(record);
                return record;
            }
            finally { CryptographicOperations.ZeroMemory(clear); }
        }
        finally { CryptographicOperations.ZeroMemory(protectedBytes); }
    }

    private async Task WriteAtomicAsync(UpdateLifecycleRecord record, CancellationToken cancellationToken)
    {
        ValidateRecord(record);
        var clear = JsonSerializer.SerializeToUtf8Bytes(record, Json);
        if (clear.Length > _maximumRecordBytes) throw new InvalidOperationException("Update journal record exceeds its configured limit.");
        byte[] protectedBytes;
        try { protectedBytes = _protector.Protect(clear); }
        finally { CryptographicOperations.ZeroMemory(clear); }
        var target = RecordPath(record.OperationId);
        var temp = Path.Combine(_directory, "." + record.OperationId.ToString("N") + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            EnsureSafeDirectory();
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await stream.WriteAsync(protectedBytes, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            EnsureNotReparsePoint(temp);
            EnsureSafeDirectory();
            if (File.Exists(target)) EnsureNotReparsePoint(target);
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedBytes);
            if (File.Exists(temp) && !IsReparsePoint(temp)) File.Delete(temp);
        }
    }

    private async Task<FileStream> AcquireAsync(CancellationToken cancellationToken)
    {
        EnsureSafeDirectory();
        var path = Path.Combine(_directory, LockFileName);
        var stopAt = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (File.Exists(path)) EnsureNotReparsePoint(path);
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1,
                    FileOptions.WriteThrough);
            }
            catch (IOException) when (DateTime.UtcNow < stopAt)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(40), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private string RecordPath(Guid id) => Path.Combine(_directory, id.ToString("N") + ".update");
    private void EnsureSafeDirectory()
    {
        if (!Directory.Exists(_directory) || HasReparseAncestor(_directory))
            throw new InvalidOperationException("The configured update journal directory is unavailable or unsafe.");
    }

    private static bool HasReparseAncestor(string path)
    {
        var current = Path.GetFullPath(path);
        while (true)
        {
            if (Directory.Exists(current) && IsReparsePoint(current)) return true;
            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                return false;
            current = parent;
        }
    }

    private static bool IsReparsePoint(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    private static void EnsureNotReparsePoint(string path)
    {
        if (IsReparsePoint(path)) throw new CryptographicException("Update journal reparse points are rejected.");
    }
    private static void ValidateId(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("Operation id is required.", nameof(id));
    }
    private static void ValidateRecord(UpdateLifecycleRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.OperationId == Guid.Empty || record.OfferId == Guid.Empty || record.Revision < 0 ||
            !Enum.IsDefined(record.Status) || string.IsNullOrWhiteSpace(record.CurrentVersion) ||
            string.IsNullOrWhiteSpace(record.TargetVersion) || record.PackageLength is < 0)
            throw new InvalidOperationException("Update journal record is invalid.");
    }
}
