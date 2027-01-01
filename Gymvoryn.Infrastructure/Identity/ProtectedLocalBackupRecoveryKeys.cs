using System.Security.Cryptography;
using System.Text.Json;
using Gymvoryn.Backup;
using Microsoft.AspNetCore.DataProtection;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>
/// Durable one-computer recovery key ring for local installation backups. The serialized
/// key material is protected by the final service identity's Data Protection provider.
/// This is not a portable recovery credential and does not qualify new-computer recovery.
/// </summary>
public sealed class ProtectedLocalBackupRecoveryKeys : IRecoveryKeys, IDisposable
{
    private const int Format = 1;
    private const int MaximumFileBytes = 64 * 1024;
    private readonly object _gate = new();
    private readonly string _path;
    private readonly IDataProtector _protector;
    private readonly Dictionary<Guid, byte[]> _keys;
    private Guid _active;
    private bool _disposed;

    private sealed record Persisted(int Version, Guid Active, Dictionary<Guid, byte[]> Keys);

    private ProtectedLocalBackupRecoveryKeys(string path, IDataProtector protector, Persisted value)
    {
        _path = path;
        _protector = protector;
        _active = value.Active;
        _keys = value.Keys;
    }

    public Guid Active
    {
        get { lock (_gate) { ThrowIfDisposed(); return _active; } }
    }

    public static ProtectedLocalBackupRecoveryKeys InitializeOrOpen(string path, IDataProtector protector)
    {
        ArgumentNullException.ThrowIfNull(protector);
        var full = ValidatePath(path);
        EnsureSafeParents(full);
        if (File.Exists(full)) return Open(full, protector);

        var material = new Dictionary<Guid, byte[]> { [Guid.NewGuid()] = RandomNumberGenerator.GetBytes(32) };
        var value = new Persisted(Format, material.Keys.Single(), material);
        try
        {
            Write(full, protector, value);
            return new ProtectedLocalBackupRecoveryKeys(full, protector, Clone(value));
        }
        catch (IOException) when (File.Exists(full))
        {
            foreach (var key in material.Values) CryptographicOperations.ZeroMemory(key);
            return Open(full, protector);
        }
        finally
        {
            foreach (var key in material.Values) CryptographicOperations.ZeroMemory(key);
        }
    }

    public static ProtectedLocalBackupRecoveryKeys Open(string path, IDataProtector protector)
    {
        ArgumentNullException.ThrowIfNull(protector);
        var full = ValidatePath(path);
        EnsureSafeParents(full);
        var info = new FileInfo(full);
        if (!info.Exists || info.Length is <= 0 or > MaximumFileBytes ||
            (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new CryptographicException("Protected installation backup recovery key ring is unavailable.");

        var ciphertext = File.ReadAllBytes(full);
        byte[]? clear = null;
        try
        {
            clear = protector.Unprotect(ciphertext);
            if (clear.Length is <= 0 or > MaximumFileBytes) throw new CryptographicException();
            var value = JsonSerializer.Deserialize<Persisted>(clear)
                ?? throw new CryptographicException("Protected recovery key ring is invalid.");
            Validate(value);
            try { return new ProtectedLocalBackupRecoveryKeys(full, protector, Clone(value)); }
            finally { foreach (var key in value.Keys.Values) CryptographicOperations.ZeroMemory(key); }
        }
        catch (Exception error) when (error is JsonException or FormatException)
        {
            throw new CryptographicException("Protected recovery key ring is invalid.", error);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(ciphertext);
            if (clear is not null) CryptographicOperations.ZeroMemory(clear);
        }
    }

    public byte[] Open(Guid id)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            if (!_keys.TryGetValue(id, out var key)) throw new CryptographicException("Backup recovery key is unavailable.");
            return (byte[])key.Clone();
        }
    }

    public Guid Rotate()
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            if (_keys.Count >= 64) throw new InvalidOperationException("Recovery key ring reached its safe rotation limit; retain old-key recovery before pruning.");
            var next = Guid.NewGuid();
            _keys.Add(next, RandomNumberGenerator.GetBytes(32));
            var snapshot = new Persisted(Format, next, CloneKeys(_keys));
            try
            {
                Write(_path, _protector, snapshot);
                _active = next;
                return next;
            }
            catch
            {
                CryptographicOperations.ZeroMemory(_keys[next]);
                _keys.Remove(next);
                throw;
            }
            finally
            {
                foreach (var key in snapshot.Keys.Values) CryptographicOperations.ZeroMemory(key);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            foreach (var key in _keys.Values) CryptographicOperations.ZeroMemory(key);
            _keys.Clear();
            _disposed = true;
        }
    }

    private static string ValidatePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            path.StartsWith(@"\\", StringComparison.Ordinal) || path.Split('/', '\\').Any(x => x is "." or ".."))
            throw new InvalidDataException("Recovery key ring path must be an approved absolute local path.");
        return Path.GetFullPath(path);
    }

    private static void EnsureSafeParents(string full)
    {
        for (var directory = new DirectoryInfo(Path.GetDirectoryName(full)!); directory is not null; directory = directory.Parent)
        {
            directory.Refresh();
            if (!directory.Exists || (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Recovery key ring parent is missing or traverses a reparse point.");
        }
        if (File.Exists(full) && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Recovery key ring reparse point is rejected.");
    }

    private static void Write(string full, IDataProtector protector, Persisted value)
    {
        EnsureSafeParents(full);
        var json = JsonSerializer.SerializeToUtf8Bytes(value);
        byte[]? encrypted = null;
        var temp = Path.Combine(Path.GetDirectoryName(full)!, ".gymvoryn-keyring-" + Guid.NewGuid().ToString("N") + ".pending");
        try
        {
            if (json.Length > MaximumFileBytes) throw new InvalidDataException("Recovery key ring exceeds its size bound.");
            encrypted = protector.Protect(json);
            if (encrypted.Length is <= 0 or > MaximumFileBytes) throw new InvalidDataException("Protected recovery key ring exceeds its size bound.");
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       4096, FileOptions.WriteThrough))
            {
                stream.Write(encrypted);
                stream.Flush(flushToDisk: true);
            }
            EnsureSafeParents(full);
            File.Move(temp, full, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(json);
            if (encrypted is not null) CryptographicOperations.ZeroMemory(encrypted);
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
        }
    }

    private static void Validate(Persisted value)
    {
        if (value.Version != Format || value.Active == Guid.Empty || value.Keys is null ||
            value.Keys.Count is < 1 or > 64 || !value.Keys.ContainsKey(value.Active) ||
            value.Keys.Any(pair => pair.Key == Guid.Empty || pair.Value is not { Length: 32 }))
            throw new CryptographicException("Protected recovery key ring is invalid.");
    }

    private static Persisted Clone(Persisted value) => new(value.Version, value.Active, CloneKeys(value.Keys));
    private static Dictionary<Guid, byte[]> CloneKeys(IReadOnlyDictionary<Guid, byte[]> keys) =>
        keys.ToDictionary(pair => pair.Key, pair => (byte[])pair.Value.Clone());

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ProtectedLocalBackupRecoveryKeys));
    }
}
