using System.Runtime.Versioning;
using System.Security.Cryptography;
using Gymvoryn.Application.Security;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Gymvoryn.Sync;

public static class BackgroundSync
{
    public static void AddLocalSync(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<OfflineLicenses>();
        if(OperatingSystem.IsWindows() && configuration.GetValue<bool>("Backup:Local:Enabled"))
            services.AddHostedService<LocalBackup>();
        if (configuration.GetValue<bool>("Sync:Enabled"))
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            services.AddHostedService<SyncWorker>();
        }
    }
}

[SupportedOSPlatform("windows")]
internal sealed class SyncWorker(IConfiguration config, OfflineLicenses licensing, ILogger<SyncWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = Math.Clamp(config.GetValue("Sync:IntervalSeconds", 60), 30, 3600);
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!Uri.TryCreate(config["Activation:CloudOrigin"], UriKind.Absolute, out var uri) ||
                    uri.Scheme != "https" || uri.UserInfo != "" || uri.PathAndQuery != "/" || uri.Fragment != "")
                    throw new InvalidOperationException();
                using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
                { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(15) };
                await Once(config.GetConnectionString("LocalDatabase")!, client, stoppingToken, licensing);
                failures = 0;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception)
            {
                failures++;
                log.LogWarning("Synchronization unavailable. The local queue is preserved.");
            }
            await Task.Delay(TimeSpan.FromSeconds(failures == 0 ? interval : Math.Max(interval, LocalEngine.Delay(failures))), stoppingToken);
        }
    }

    internal static async Task<bool> Once(string connection, HttpClient cloud, CancellationToken ct, OfflineLicenses? licensing = null)
    {
        var settings = new NpgsqlConnectionStringBuilder(connection);
        if (settings.Username != "gym_local" || cloud.BaseAddress?.Scheme != "https") throw new InvalidOperationException();
        StoreOptions.Configure(new DbContextOptionsBuilder<LocalDbContext>(), connection, true);
        settings.Pooling = false;
        await using var lease = new NpgsqlConnection(settings.ConnectionString);
        await lease.OpenAsync(ct);
        await using var acquire = new NpgsqlCommand("SELECT pg_try_advisory_lock(60248232)", lease);
        if (await acquire.ExecuteScalarAsync(ct) is not true) return false;
        await using var read = new NpgsqlCommand("SELECT tenant_id,installation_id,key_name,public_key FROM public.local_binding", lease);
        Guid tenant, id;
        string alias, pub;
        await using (var row = await read.ExecuteReaderAsync(ct))
        {
            if (!await row.ReadAsync(ct) || row.IsDBNull(2) || row.IsDBNull(3)) return false;
            tenant = row.GetGuid(0); id = row.GetGuid(1); alias = row.GetString(2); pub = row.GetString(3);
        }
        if (!alias.StartsWith("Gymvoryn-", StringComparison.Ordinal)) throw new InvalidDataException();
        using var handle = CngKey.Open(alias, CngProvider.MicrosoftSoftwareKeyStorageProvider);
        if (handle.IsMachineKey || handle.ExportPolicy != CngExportPolicies.None) throw new InvalidDataException();
        using var key = new ECDsaCng(handle);
        if (Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()) != pub) throw new InvalidDataException();
        var scope = await Protocol.Run(connection, new Binding(tenant, id, Guid.Empty, 0), true,
            (db, token) => db.Installations.Where(x => x.Id == id).Select(x => new Binding(tenant, id, x.BranchId, x.Version)).SingleAsync(token), ct);
        var transport = new Transport(cloud, scope, key);
        var identity = new Gymvoryn.Licensing.LicenseScope(scope.Tenant, scope.Installation, scope.Branch, scope.Generation,
            Gymvoryn.Licensing.CommercialSignature.Thumbprint(pub));
        if (licensing != null) await licensing.Poll(connection, identity, transport, ct);
        var complete=false;
        try { complete=await new Cycle(connection, scope, transport.Send).Tick(ct); }
        catch (HttpRequestException ex) when (licensing != null && ex.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized)
        {
            await licensing.Deny(connection, identity, ct);
            throw;
        }
        if(licensing?.MembersEnabled==true&&await licensing.Check(connection,identity,ct) is {} leaseGrant&&leaseGrant.Features.Contains("members"))
            await new MemberReplica(connection,leaseGrant,licensing.Pins(),TimeProvider.System).Tick(transport.Members,ct);
        return complete;
    }
}
