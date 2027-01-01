using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace Gymvoryn.Infrastructure.Identity;

public sealed record LocalDeploymentConfiguration(int FormatVersion, string LocalDatabase,
    string LocalSetup, string TlsCertificateSha256, string ActivationOperatorCode, string ActivationCloudOrigin);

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
