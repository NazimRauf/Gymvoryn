using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record ReportWorkerAvailability(bool Enabled, string Reason, bool DurableKeys, bool SharedKeyRing);

internal static class ReportWorkerRuntime
{
    internal static ReportWorkerAvailability Configure(IServiceCollection services, bool local,
        string? workerConnection, IConfiguration? configuration, IDataProtectionBuilder protection)
    {
        if (local) return new(false, "cloud_worker_only", false, false);

        string? username;
        try
        {
            username = string.IsNullOrWhiteSpace(workerConnection)
                ? null : new Npgsql.NpgsqlConnectionStringBuilder(workerConnection).Username;
        }
        catch (ArgumentException) { username = null; }
        if (!string.Equals(username, "gym_report_worker", StringComparison.Ordinal))
            return new(false, "dedicated_worker_connection_unconfigured", false, false);

        var path = configuration?["DataProtection:ReportKeyRingPath"];
        var primaryPin = NormalizePin(configuration?["DataProtection:ReportKeyProtectorSha256"]);
        var shared = bool.TryParse(configuration?["DataProtection:SharedKeyRing"], out var isShared) && isShared;
        if (path is null || !Path.IsPathFullyQualified(path) || primaryPin is null || !Directory.Exists(path))
            return new(false, "protected_durable_key_ring_unavailable", false, shared);
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                return new(false, "protected_durable_key_ring_unavailable", false, shared);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, "protected_durable_key_ring_unavailable", false, shared);
        }

        var pins = new[] { primaryPin }
            .Concat((configuration?["DataProtection:PreviousKeyProtectorsSha256"] ?? "")
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(NormalizePin).Where(x => x is not null).Cast<string>())
            .Distinct(StringComparer.Ordinal).ToArray();
        var certificates = new List<X509Certificate2>();
        try
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            foreach (var pin in pins)
            {
                var cert = store.Certificates.Cast<X509Certificate2>()
                    .FirstOrDefault(x => NormalizePin(x.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256)) == pin && x.HasPrivateKey &&
                        x.NotBefore.ToUniversalTime() <= DateTime.UtcNow && x.NotAfter.ToUniversalTime() > DateTime.UtcNow);
                if (cert is not null) certificates.Add(new X509Certificate2(cert));
            }
            var primary = certificates.FirstOrDefault(x => NormalizePin(x.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256)) == primaryPin);
            if (primary is null)
            {
                Dispose(certificates);
                return new(false, "key_protector_unavailable", false, shared);
            }

            protection.PersistKeysToFileSystem(new DirectoryInfo(path));
            protection.ProtectKeysWithCertificate(primary);
            protection.UnprotectKeysWithAnyCertificate(certificates.ToArray());
            // The builder retains the certificate instances for the host lifetime.
            return shared
                ? new ReportWorkerAvailability(true, "configured_shared_key_ring", true, true)
                : new ReportWorkerAvailability(true, "configured_single_host_key_ring", true, false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                  System.Security.Cryptography.CryptographicException or InvalidOperationException)
        {
            Dispose(certificates);
            return new(false, "protected_durable_key_ring_unavailable", false, shared);
        }
    }

    private static string? NormalizePin(string? value)
    {
        if (value is not { Length: 64 } || !value.All(Uri.IsHexDigit)) return null;
        return value.ToUpperInvariant();
    }

    private static void Dispose(IEnumerable<X509Certificate2> values)
    {
        foreach (var value in values) value.Dispose();
    }
}
