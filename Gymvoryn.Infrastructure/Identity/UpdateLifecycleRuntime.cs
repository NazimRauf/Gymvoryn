using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography;
using Gymvoryn.Application.Updates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record UpdateLifecycleStoreAvailability(bool Enabled, string Reason, bool DurableKeys,
    bool SharedKeyRing);
internal sealed record UpdateLifecycleWorkerAvailability(bool Enabled, string Reason);

internal static class UpdateLifecycleRuntime
{
    internal static UpdateLifecycleWorkerAvailability ConfigureWorker(IServiceCollection services, bool local,
        IConfiguration? configuration, UpdateLifecycleStoreAvailability store)
    {
        if (!local) return new(false, "local_updater_only");
        if (!bool.TryParse(configuration?["Updates:WorkerEnabled"], out var enabled) || !enabled)
            return new(false, "worker_disabled");
        if (!store.Enabled)
            throw new InvalidOperationException("The update worker was enabled without a protected single-host lifecycle store.");

        var feedText = configuration?["Updates:FeedUri"];
        if (!Uri.TryCreate(feedText, UriKind.Absolute, out var feed) || feed.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(feed.UserInfo) || !string.IsNullOrEmpty(feed.Fragment))
            throw new InvalidOperationException("The update worker requires a validated HTTPS feed URI.");
        var staging = configuration?["Updates:PackageStagingDirectory"];
        if (!IsConfiguredDirectory(staging) || IsReparse(staging!))
            throw new InvalidOperationException("The update worker requires a pre-provisioned protected staging directory.");

        var keys = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var item in configuration!.GetSection("Updates:TrustedPublicKeys").GetChildren())
        {
            if (string.IsNullOrWhiteSpace(item.Key) || keys.ContainsKey(item.Key))
                throw new InvalidOperationException("The update worker trusted-key configuration is invalid.");
            byte[]? encoded = null;
            try
            {
                encoded = Convert.FromBase64String(item.Value ?? "");
                using var rsa = RSA.Create();
                rsa.ImportSubjectPublicKeyInfo(encoded, out var consumed);
                if (consumed != encoded.Length || rsa.KeySize < 2048)
                    throw new CryptographicException();
                keys.Add(item.Key, encoded);
                encoded = null;
            }
            catch (Exception error) when (error is FormatException or CryptographicException)
            {
                throw new InvalidOperationException("Update trust entries must be RSA SubjectPublicKeyInfo public keys.");
            }
            finally { if (encoded is not null) CryptographicOperations.ZeroMemory(encoded); }
        }
        if (keys.Count is < 1 or > 16)
            throw new InvalidOperationException("The update worker requires between one and sixteen trusted public keys.");

        var currentVersion = configuration["Updates:CurrentVersion"];
        if (string.IsNullOrWhiteSpace(currentVersion) || !Version.TryParse(currentVersion, out var version) ||
            version.Build < 0 || version.Revision != -1)
            throw new InvalidOperationException("The update worker requires a strict three-part current application version.");
        var platform = configuration["Updates:Platform"];
        if (!string.Equals(platform, "windows-x64", StringComparison.Ordinal))
            throw new InvalidOperationException("The update worker platform must be explicitly windows-x64.");
        if (!int.TryParse(configuration["Updates:PollSeconds"], out var pollSeconds) || pollSeconds is < 15 or > 3600)
            throw new InvalidOperationException("The update worker poll interval must be between 15 and 3600 seconds.");

        var needed = new[] { typeof(IVerifiedUpdateBackupGate), typeof(IUpdateServiceCoordinator),
            typeof(IUpdateInstallerHandoff), typeof(IUpdateHealthCheck), typeof(IUpdateRollbackCompatibility) };
        var missing = needed.Where(type => !services.Any(x => x.ServiceType == type)).ToArray();
        if (missing.Length != 0)
            throw new InvalidOperationException("The update worker requires qualified backup, service, installer, health and rollback providers before it can start.");

        var options = new SignedUpdatePackageStagerOptions(Path.GetFullPath(staging!), currentVersion, platform!,
            feed, keys);
        services.AddSingleton<IAuthenticatedUpdateDiscovery>(_ => new HttpsUpdateDiscovery(
            HttpsUpdateDiscovery.CreateDefaultTransport(TimeSpan.FromSeconds(15)), feed));
        services.AddSingleton<IVerifiedUpdatePackageStager>(_ => new SignedUpdatePackageStagerAdapter(
            new SignedUpdateStager(SignedUpdateStager.CreateDefaultTransport(TimeSpan.FromMinutes(5))),
            TimeProvider.System, options));
        services.AddSingleton<UpdateLifecycle>();
        services.AddHostedService(provider => new UpdateLifecycleWorker(
            provider.GetRequiredService<UpdateLifecycle>(), provider.GetRequiredService<IUpdateLifecycleStore>(),
            provider.GetRequiredService<IAuthenticatedUpdateDiscovery>(), provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<UpdateLifecycleWorker>>(),
            $"{Environment.MachineName}:Gymvoryn.Local.API", currentVersion, true,
            TimeSpan.FromSeconds(pollSeconds)));
        return new(true, "enabled_with_explicitly_registered_lifecycle_providers");
    }

    internal static UpdateLifecycleStoreAvailability Configure(IServiceCollection services, bool local,
        IConfiguration? configuration, IDataProtectionBuilder protection)
    {
        // The local updater is opt-in. No path, key ring, or certificate is created or inferred here.
        if (!local) return new(false, "local_updater_only", false, false);
        var path = configuration?["Updates:LifecycleStorePath"];
        var keyPath = configuration?["Updates:LifecycleKeyRingPath"];
        var primaryPin = NormalizePin(configuration?["Updates:LifecycleKeyProtectorSha256"]);
        var shared = bool.TryParse(configuration?["Updates:LifecycleSharedKeyRing"], out var requestedShared) && requestedShared;
        // The current journal coordinates one host with Windows file locks. A shared key ring
        // alone does not make its operation leases safe across hosts, so fail closed on that request.
        if (shared) return new(false, "multi_host_update_store_unqualified", false, true);
        if (!IsConfiguredDirectory(path) || !IsConfiguredDirectory(keyPath) || primaryPin is null ||
            IsReparse(path!) || IsReparse(keyPath!))
            return new(false, "protected_update_store_not_configured", false, shared);

        path = Path.GetFullPath(path!);
        keyPath = Path.GetFullPath(keyPath!);

        var pins = new[] { primaryPin }
            .Concat((configuration?["Updates:LifecyclePreviousKeyProtectorsSha256"] ?? "")
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(NormalizePin).Where(x => x is not null).Cast<string>())
            .Distinct(StringComparer.Ordinal).ToArray();
        var certificates = new List<X509Certificate2>();
        try
        {
            using var certStore = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            certStore.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            foreach (var pin in pins)
            {
                var certificate = certStore.Certificates.Cast<X509Certificate2>().FirstOrDefault(cert =>
                    NormalizePin(cert.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256)) == pin &&
                    cert.HasPrivateKey && cert.NotBefore.ToUniversalTime() <= DateTime.UtcNow &&
                    cert.NotAfter.ToUniversalTime() > DateTime.UtcNow);
                if (certificate is not null) certificates.Add(new X509Certificate2(certificate));
            }
            var primary = certificates.FirstOrDefault(cert =>
                NormalizePin(cert.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256)) == primaryPin);
            if (primary is null)
            {
                Dispose(certificates);
                certificates.Clear();
                return new(false, "update_key_protector_unavailable", false, shared);
            }

            protection.PersistKeysToFileSystem(new DirectoryInfo(keyPath));
            protection.ProtectKeysWithCertificate(primary);
            protection.UnprotectKeysWithAnyCertificate(certificates.ToArray());
            // The Data Protection builder owns these certificate objects for the host lifetime.
            certificates.Clear();
            services.AddSingleton<IUpdateLifecycleStore>(provider => new ProtectedFileUpdateLifecycleStore(
                new UpdateLifecycleFileStoreOptions(path),
                provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("Gymvoryn.UpdateLifecycle.v1")));
            return new(true, shared ? "configured_single_host_store_shared_key_ring_unqualified" : "configured_single_host_store",
                true, shared);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                  System.Security.Cryptography.CryptographicException or InvalidOperationException)
        {
            return new(false, "protected_update_store_unavailable", false, shared);
        }
        finally { Dispose(certificates); }
    }

    private static bool IsReparse(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    private static bool IsConfiguredDirectory(string? path) => path is { Length: > 0 } &&
        Path.IsPathFullyQualified(path) && (!OperatingSystem.IsWindows() || !path.StartsWith(@"\\", StringComparison.Ordinal)) &&
        Directory.Exists(path);

    private static string? NormalizePin(string? pin) => pin is { Length: 64 } && pin.All(Uri.IsHexDigit)
        ? pin.ToUpperInvariant() : null;

    private static void Dispose(IEnumerable<X509Certificate2> certificates)
    {
        foreach (var certificate in certificates) certificate.Dispose();
    }
}
