using System.Security.Cryptography.X509Certificates;
using Gymvoryn.Application.Updates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record UpdateLifecycleStoreAvailability(bool Enabled, string Reason, bool DurableKeys,
    bool SharedKeyRing);

internal static class UpdateLifecycleRuntime
{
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
