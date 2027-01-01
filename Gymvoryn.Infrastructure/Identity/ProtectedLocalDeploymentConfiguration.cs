using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;

namespace Gymvoryn.Infrastructure.Identity;

public sealed record LocalDeploymentConfiguration(int FormatVersion, string LocalDatabase,
    string LocalSetup, string TlsCertificateSha256, string ActivationOperatorCode, string ActivationCloudOrigin,
    string? BackupDatabase = null, string? BackupDirectory = null, string? PostgresToolsDirectory = null,
    Dictionary<string, string>? PostgresToolSha256 = null, string? RecoveryStageDatabase = null);

/// <summary>Loads an authenticated-encrypted local deployment payload. Plain connection strings
/// are never read from appsettings, command arguments, or logs. The protector is provided by the
/// host under its final service identity.</summary>
public static class ProtectedLocalDeploymentConfigurationProvider
{
    private const int MaximumCiphertextBytes = 64 * 1024;
    private const int MaximumPlaintextBytes = 16 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static LocalDeploymentConfiguration Load(string path, IDataProtector protector)
    {
        ArgumentNullException.ThrowIfNull(protector);
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new InvalidOperationException("Protected deployment configuration path is invalid.");
        var full = Path.GetFullPath(path);
        EnsureSafeParents(full);
        var info = new FileInfo(full);
        if (!info.Exists || info.Length is <= 0 or > MaximumCiphertextBytes)
            throw new InvalidOperationException("Protected deployment configuration is missing or outside size limits.");
        var encrypted = File.ReadAllBytes(full);
        try
        {
            var clear = protector.Unprotect(encrypted);
            try
            {
                if (clear.Length is <= 0 or > MaximumPlaintextBytes)
                    throw new CryptographicException("Protected deployment configuration size is invalid.");
                var value = JsonSerializer.Deserialize<LocalDeploymentConfiguration>(clear, Json)
                    ?? throw new CryptographicException("Protected deployment configuration is invalid.");
                Validate(value);
                return value;
            }
            finally { CryptographicOperations.ZeroMemory(clear); }
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException("Protected deployment configuration could not be authenticated.");
        }
        finally { CryptographicOperations.ZeroMemory(encrypted); }
    }

    public static byte[] Protect(LocalDeploymentConfiguration value, IDataProtector protector)
    {
        ArgumentNullException.ThrowIfNull(protector);
        Validate(value);
        var clear = JsonSerializer.SerializeToUtf8Bytes(value, Json);
        try
        {
            if (clear.Length > MaximumPlaintextBytes) throw new InvalidOperationException("Deployment configuration exceeds the size limit.");
            return protector.Protect(clear);
        }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }

    /// <summary>Validates and atomically publishes a protected deployment payload. The parent
    /// directory must already exist and be controlled by the installer/operator; this method
    /// never creates directories or changes ACLs.</summary>
    public static void SaveProtectedAtomically(string path, LocalDeploymentConfiguration value, IDataProtector protector)
    {
        ArgumentNullException.ThrowIfNull(protector);
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new InvalidOperationException("Protected deployment configuration path is invalid.");
        var full = Path.GetFullPath(path);
        EnsureSafeParents(full);
        var parent = Path.GetDirectoryName(full) ?? throw new InvalidOperationException("Protected configuration parent directory is unavailable.");
        if (!Directory.Exists(parent)) throw new InvalidOperationException("Protected configuration parent directory must be provisioned first.");
        var bytes = Protect(value, protector);
        var temporary = Path.Combine(parent, $".gymvoryn-config-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (Load(temporary, protector) != value)
                throw new CryptographicException("Protected deployment configuration did not verify in staging.");
            EnsureSafeParents(full);
            File.Move(temporary, full, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    /// <summary>Prepares the protected deployment payload only when the selected installed
    /// machine certificate is trusted for loopback HTTPS. Certificate trust/revocation is
    /// checked during provisioning; service startup rechecks certificate identity and validity
    /// without requiring online revocation access.</summary>
    public static void ProvisionTrustedAndSave(string path, LocalDeploymentConfiguration value, IDataProtector protector)
    {
        Validate(value);
        using var certificate = OpenInstalledTlsCertificate(value);
        ValidateTlsServerCertificate(certificate, revocationMode: X509RevocationMode.Online);
        SaveProtectedAtomically(path, value, protector);
    }

    public static X509Certificate2 OpenInstalledTlsCertificate(LocalDeploymentConfiguration value)
    {
        Validate(value);
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        var found = store.Certificates.Cast<X509Certificate2>().FirstOrDefault(certificate =>
            certificate.HasPrivateKey && certificate.NotBefore <= DateTime.Now && certificate.NotAfter > DateTime.Now &&
            StringComparer.OrdinalIgnoreCase.Equals(Convert.ToHexString(SHA256.HashData(certificate.RawData)), value.TlsCertificateSha256));
        if (found is null) throw new InvalidOperationException("Configured TLS certificate is unavailable or its private key cannot be accessed by this service identity.");
        ValidateTlsServerCertificate(found, revocationMode: X509RevocationMode.NoCheck);
        return new X509Certificate2(found);
    }

    /// <summary>Requires a currently-valid server-auth certificate with loopback SANs and an
    /// OS-trusted, revocation-checked chain. It does not add certificates or trust roots.</summary>
    public static void ValidateTlsServerCertificate(X509Certificate2 certificate, DateTimeOffset? now = null,
        X509RevocationMode revocationMode = X509RevocationMode.Online)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        var at = (now ?? DateTimeOffset.UtcNow).UtcDateTime;
        if (!certificate.HasPrivateKey || certificate.NotBefore.ToUniversalTime() > at || certificate.NotAfter.ToUniversalTime() <= at)
            throw new InvalidOperationException("TLS certificate must be current and its private key must be accessible to the service identity.");
        const string serverAuth = "1.3.6.1.5.5.7.3.1";
        var eku = certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().FirstOrDefault();
        if (eku is null || !eku.EnhancedKeyUsages.Cast<Oid>().Any(oid => oid.Value == serverAuth))
            throw new InvalidOperationException("TLS certificate is not authorized for server authentication.");
        var san = certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>().FirstOrDefault();
        var dnsNames = san?.EnumerateDnsNames().ToArray() ?? [];
        var addresses = san?.EnumerateIPAddresses().ToArray() ?? [];
        if (!dnsNames.Contains("localhost", StringComparer.OrdinalIgnoreCase) ||
            !addresses.Contains(System.Net.IPAddress.Loopback))
            throw new InvalidOperationException("TLS certificate must identify localhost and the loopback IPv4 endpoint in Subject Alternative Name.");
        if (!Enum.IsDefined(revocationMode)) throw new ArgumentOutOfRangeException(nameof(revocationMode));
        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = revocationMode;
        chain.ChainPolicy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
        chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
        chain.ChainPolicy.VerificationTime = at;
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid(serverAuth));
        if (!chain.Build(certificate))
            throw new InvalidOperationException("TLS certificate chain or revocation status could not be validated by Windows.");
    }

    public static int InstalledHttpsPort(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured)) return 55443;
        if (!int.TryParse(configured, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var port) || port is < 1024 or > 65535)
            throw new InvalidOperationException("Installed HTTPS port must be between 1024 and 65535.");
        return port;
    }

    public static int ValidateInstalledEndpointProfile(bool hasConfiguredEndpoints, string? urls, string? port)
    {
        if (hasConfiguredEndpoints || !string.IsNullOrWhiteSpace(urls))
            throw new InvalidOperationException("Installed service refuses externally configured or non-TLS listeners.");
        return InstalledHttpsPort(port);
    }

    private static void Validate(LocalDeploymentConfiguration value)
    {
        if (value.FormatVersion != 1 || string.IsNullOrWhiteSpace(value.LocalDatabase) ||
            string.IsNullOrWhiteSpace(value.LocalSetup) || value.LocalDatabase.Length > 4096 || value.LocalSetup.Length > 4096 ||
            value.TlsCertificateSha256 is not { Length: 64 } ||
            value.TlsCertificateSha256.Any(ch => !Uri.IsHexDigit(ch)) ||
            value.ActivationOperatorCode is not { Length: 64 } ||
            value.ActivationOperatorCode.Any(ch => !Uri.IsHexDigit(ch)) ||
            !Uri.TryCreate(value.ActivationCloudOrigin, UriKind.Absolute, out var activationOrigin) ||
            activationOrigin.Scheme != Uri.UriSchemeHttps || activationOrigin.UserInfo.Length != 0 ||
            activationOrigin.AbsolutePath != "/" || activationOrigin.Query.Length != 0 || activationOrigin.Fragment.Length != 0)
            throw new CryptographicException("Protected deployment configuration fields are invalid.");
        var runtime = new Npgsql.NpgsqlConnectionStringBuilder(value.LocalDatabase);
        var setup = new Npgsql.NpgsqlConnectionStringBuilder(value.LocalSetup);
        if (runtime.Username != "gym_local" || setup.Username != "gym_local_setup" ||
            runtime.NoResetOnClose || setup.NoResetOnClose || runtime.Multiplexing || setup.Multiplexing ||
            runtime.IncludeErrorDetail || setup.IncludeErrorDetail || runtime.LogParameters || setup.LogParameters)
            throw new CryptographicException("Protected database roles or connection options are not allowed.");
        if ((runtime.Host is not ("localhost" or "127.0.0.1" or "::1") && runtime.SslMode != Npgsql.SslMode.VerifyFull) ||
            (setup.Host is not ("localhost" or "127.0.0.1" or "::1") && setup.SslMode != Npgsql.SslMode.VerifyFull))
            throw new CryptographicException("Remote database connections require verified TLS.");

        var backupFields = new[] { value.BackupDatabase, value.BackupDirectory, value.PostgresToolsDirectory };
        if (backupFields.All(string.IsNullOrWhiteSpace))
        {
            if (value.PostgresToolSha256 is { Count: > 0 } || !string.IsNullOrWhiteSpace(value.RecoveryStageDatabase))
                throw new CryptographicException("PostgreSQL tool hashes and isolated recovery credentials require the complete backup configuration.");
            return;
        }
        if (backupFields.Any(string.IsNullOrWhiteSpace) || value.BackupDatabase!.Length > 4096 ||
            !Path.IsPathFullyQualified(value.BackupDirectory!) || !Path.IsPathFullyQualified(value.PostgresToolsDirectory!) ||
            HasTraversal(value.BackupDirectory!) || HasTraversal(value.PostgresToolsDirectory!))
            throw new CryptographicException("The full backup configuration is incomplete or contains an unsafe path.");

        var backupDatabase = value.BackupDatabase!;
        var backupDirectory = value.BackupDirectory!;
        var toolsDirectory = value.PostgresToolsDirectory!;
        var backup = new Npgsql.NpgsqlConnectionStringBuilder(backupDatabase);
        if (!string.Equals(backup.Database, setup.Database, StringComparison.Ordinal) || backup.Port != setup.Port)
            throw new CryptographicException("The backup credential must target the same database instance as the local setup credential.");
        if (backup.Username != "gym_backup_reader" || string.IsNullOrEmpty(backup.Password) ||
            backup.Host is not ("localhost" or "127.0.0.1" or "::1") ||
            backup.SslMode != Npgsql.SslMode.VerifyFull ||
            backup.NoResetOnClose || backup.Multiplexing || backup.IncludeErrorDetail || backup.LogParameters ||
            !Regex.IsMatch(backup.Database ?? string.Empty, @"\Agym_[a-z0-9_]{1,50}\z", RegexOptions.CultureInvariant))
            throw new CryptographicException("The full backup database credential must be a local, restricted gym_backup_reader credential.");
        if (value.PostgresToolSha256 is not { Count: 3 } hashes ||
            !new[] { "pg_dump", "pg_restore", "psql" }.All(hashes.ContainsKey) ||
            hashes.Any(item => item.Value is not { Length: 64 } || item.Value.Any(ch => !Uri.IsHexDigit(ch))))
            throw new CryptographicException("Pinned hashes for pg_dump, pg_restore and psql are required.");

        if (backupDirectory.StartsWith("\\\\", StringComparison.Ordinal) || backupDirectory.StartsWith("//", StringComparison.Ordinal) ||
            toolsDirectory.StartsWith("\\\\", StringComparison.Ordinal) || toolsDirectory.StartsWith("//", StringComparison.Ordinal) ||
            !Directory.Exists(backupDirectory) || !Directory.Exists(toolsDirectory))
            throw new CryptographicException("Backup storage and PostgreSQL tools must use existing local directories.");
        EnsureSafeParents(Path.Combine(backupDirectory, "probe"));
        EnsureSafeParents(Path.Combine(toolsDirectory, "probe"));

        if (!string.IsNullOrWhiteSpace(value.RecoveryStageDatabase))
        {
            var recovery = new Npgsql.NpgsqlConnectionStringBuilder(value.RecoveryStageDatabase);
            if (recovery.Username != "gym_recovery_stage" || string.IsNullOrWhiteSpace(recovery.Password) ||
                recovery.Host is not ("localhost" or "127.0.0.1" or "::1") || recovery.SslMode != Npgsql.SslMode.VerifyFull ||
                recovery.NoResetOnClose || recovery.Multiplexing || recovery.IncludeErrorDetail || recovery.LogParameters ||
                recovery.Port != backup.Port || string.Equals(recovery.Database, backup.Database, StringComparison.Ordinal) ||
                string.Equals(recovery.Database, setup.Database, StringComparison.Ordinal) ||
                !Regex.IsMatch(recovery.Database ?? string.Empty, @"\Agym_stage_[a-f0-9]{32}\z", RegexOptions.CultureInvariant))
                throw new CryptographicException("Recovery credentials must target one separate, pre-provisioned isolated gym_stage database with verified TLS.");
        }
    }

    private static bool HasTraversal(string path) => path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        .Any(part => part is "." or "..");

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static TemporaryPostgresPassFile CreateTemporaryBackupPassFile(LocalDeploymentConfiguration value,
        string serviceProfileDirectory)
    {
        Validate(value);
        if (value.BackupDatabase is null || value.BackupDirectory is null || value.PostgresToolsDirectory is null ||
            value.PostgresToolSha256 is null)
            throw new InvalidOperationException("Protected full backup configuration is unavailable.");
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("The installed backup credential file is supported only in the Windows service profile.");
        if (string.IsNullOrWhiteSpace(serviceProfileDirectory) || !Path.IsPathFullyQualified(serviceProfileDirectory) ||
            !Directory.Exists(serviceProfileDirectory))
            throw new InvalidOperationException("The existing service profile directory is unavailable.");
        EnsureSafeParents(Path.Combine(serviceProfileDirectory, "passfile-probe"));
        var serviceSid = WindowsIdentity.GetCurrent().User ?? throw new UnauthorizedAccessException("Service profile identity is unavailable.");
        if (!HasRestrictedCredentialAcl(new DirectoryInfo(serviceProfileDirectory).GetAccessControl(), serviceSid))
            throw new UnauthorizedAccessException("The service profile directory ACL is not restricted to the service identity, LocalSystem and local administrators.");
        CleanupStalePassFiles(serviceProfileDirectory, serviceSid);
        var settings = new Npgsql.NpgsqlConnectionStringBuilder(value.BackupDatabase);
        var password = settings.Password ?? string.Empty;
        if (password.Any(ch => ch is '\r' or '\n' or '\0'))
            throw new CryptographicException("Backup password contains unsupported credential-file characters.");
        var escaped = password.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(":", "\\:", StringComparison.Ordinal);
        var path = Path.Combine(serviceProfileDirectory, $".gymvoryn-pgpass-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       4096, FileOptions.WriteThrough))
            {
                var line = $"127.0.0.1:{settings.Port}:{settings.Database}:gym_backup_reader:{escaped}\n";
                var bytes = System.Text.Encoding.UTF8.GetBytes(line);
                try { file.Write(bytes); file.Flush(flushToDisk: true); }
                finally { CryptographicOperations.ZeroMemory(bytes); }
            }

            var fileInfo = new FileInfo(path);
            if ((fileInfo.Attributes & FileAttributes.ReparsePoint) != 0 ||
                !HasRestrictedCredentialAcl(fileInfo.GetAccessControl(), serviceSid))
                throw new UnauthorizedAccessException("The temporary backup credential file did not inherit a restricted service profile ACL.");
            return new TemporaryPostgresPassFile(path,
                new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
        }
        catch (Exception createError)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception cleanupError)
            {
                throw new InvalidOperationException("Temporary backup credential creation failed and cleanup also failed; operator cleanup is required.",
                    new AggregateException(createError, cleanupError));
            }
            throw new InvalidOperationException("Could not create a protected temporary backup credential file.", createError);
        }
    }

    /// <summary>Creates a one-operation passfile for a pre-provisioned isolated recovery-stage
    /// database. It cannot target the application database or a variable database name.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static TemporaryPostgresPassFile CreateTemporaryRecoveryStagePassFile(
        LocalDeploymentConfiguration value, string serviceProfileDirectory)
    {
        Validate(value);
        if (value.RecoveryStageDatabase is null)
            throw new InvalidOperationException("Protected isolated recovery-stage credentials are unavailable.");
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Recovery credentials are supported only in the Windows service profile.");
        if (string.IsNullOrWhiteSpace(serviceProfileDirectory) || !Path.IsPathFullyQualified(serviceProfileDirectory) ||
            !Directory.Exists(serviceProfileDirectory))
            throw new InvalidOperationException("The existing service profile directory is unavailable.");
        EnsureSafeParents(Path.Combine(serviceProfileDirectory, "recovery-passfile-probe"));
        var serviceSid = WindowsIdentity.GetCurrent().User ?? throw new UnauthorizedAccessException("Service profile identity is unavailable.");
        if (!HasRestrictedCredentialAcl(new DirectoryInfo(serviceProfileDirectory).GetAccessControl(), serviceSid))
            throw new UnauthorizedAccessException("The service profile directory ACL is not restricted to the service identity, LocalSystem and local administrators.");
        CleanupStalePassFiles(serviceProfileDirectory, serviceSid);

        var settings = new Npgsql.NpgsqlConnectionStringBuilder(value.RecoveryStageDatabase);
        var password = settings.Password ?? string.Empty;
        if (password.Any(ch => ch is '\r' or '\n' or '\0'))
            throw new CryptographicException("Recovery-stage password contains unsupported credential-file characters.");
        var escaped = password.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(":", "\\:", StringComparison.Ordinal);
        var path = Path.Combine(serviceProfileDirectory, $".gymvoryn-pgpass-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       4096, FileOptions.WriteThrough))
            {
                var line = $"127.0.0.1:{settings.Port}:{settings.Database}:gym_recovery_stage:{escaped}\n";
                var bytes = System.Text.Encoding.UTF8.GetBytes(line);
                try { file.Write(bytes); file.Flush(flushToDisk: true); }
                finally { CryptographicOperations.ZeroMemory(bytes); }
            }
            var info = new FileInfo(path);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || !HasRestrictedCredentialAcl(info.GetAccessControl(), serviceSid))
                throw new UnauthorizedAccessException("Recovery passfile did not inherit the restricted service-profile ACL.");
            return new TemporaryPostgresPassFile(path, new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
        }
        catch (Exception createError)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception cleanupError)
            {
                throw new InvalidOperationException("Recovery passfile creation failed and cleanup also failed; operator cleanup is required.",
                    new AggregateException(createError, cleanupError));
            }
            throw new InvalidOperationException("Could not create a protected recovery-stage credential file.", createError);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void CleanupStalePassFiles(string directory, SecurityIdentifier serviceSid)
    {
        foreach (var path in Directory.EnumerateFiles(directory, ".gymvoryn-pgpass-*.tmp", SearchOption.TopDirectoryOnly))
        {
            var file = new FileInfo(path);
            file.Refresh();
            if (!file.Exists) continue;
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0 ||
                !HasRestrictedCredentialAcl(file.GetAccessControl(), serviceSid))
                throw new InvalidDataException("An unsafe stale PostgreSQL credential file blocks backup execution.");
            if (file.Length > 8192) throw new InvalidDataException("Stale credential file exceeded its size bound.");
            FileStream exclusive;
            try { exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException)
            {
                // Another local backup process owns a read lease; leave its live credentials alone.
                continue;
            }
            using (exclusive)
            {
                var zeros = new byte[4096];
                var remaining = exclusive.Length;
                exclusive.Position = 0;
                while (remaining > 0)
                {
                    var count = (int)Math.Min(zeros.Length, remaining);
                    exclusive.Write(zeros, 0, count);
                    remaining -= count;
                }
                exclusive.Flush(flushToDisk: true);
            }
            File.Delete(path);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool HasRestrictedCredentialAcl(FileSystemSecurity security, SecurityIdentifier serviceSid)
    {
        try
        {
            if (!Equals(security.GetOwner(typeof(SecurityIdentifier)), serviceSid)) return false;
            var allowed = new HashSet<SecurityIdentifier>
            {
                serviceSid,
                new(WellKnownSidType.LocalSystemSid, null),
                new(WellKnownSidType.BuiltinAdministratorsSid, null)
            };
            var serviceRead = false;
            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType != AccessControlType.Allow) continue;
                if (rule.FileSystemRights == 0 || rule.IdentityReference is not SecurityIdentifier sid) continue;
                if (!allowed.Contains(sid)) return false;
                if (sid == serviceSid && (rule.FileSystemRights & FileSystemRights.ReadData) != 0) serviceRead = true;
            }
            return serviceRead;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void EnsureSafeParents(string path)
    {
        var current = new FileInfo(path);
        if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Protected configuration reparse points are rejected.");
        for (var directory = current.Directory; directory is not null; directory = directory.Parent)
            if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Protected configuration reparse traversal is rejected.");
    }
}

public sealed class TemporaryPostgresPassFile : IDisposable
{
    private readonly FileStream _readLease;
    private bool _disposed;
    internal TemporaryPostgresPassFile(string path, FileStream readLease) { Path = path; _readLease = readLease; }
    public string Path { get; }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _readLease.Dispose();
        if (!File.Exists(Path)) return;
        if ((File.GetAttributes(Path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Temporary backup credential file became a reparse point.");
        try
        {
            using var file = new FileStream(Path, FileMode.Open, FileAccess.Write, FileShare.None);
            var zeros = new byte[Math.Min(4096, checked((int)Math.Min(file.Length, 4096)))];
            long remaining = file.Length;
            file.Position = 0;
            while (remaining > 0)
            {
                var count = (int)Math.Min(zeros.Length, remaining);
                file.Write(zeros, 0, count);
                remaining -= count;
            }
            file.Flush(flushToDisk: true);
        }
        finally { File.Delete(Path); }
    }
}
