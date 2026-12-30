using Gymvoryn.Devices.Core;
using Gymvoryn.Licensing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using static Gymvoryn.Sync.Protocol;

namespace Gymvoryn.Sync;

public static class DeviceHost
{
    [SupportedOSPlatform("windows")]
    public static async Task ReplaceHikvisionSecret(IServiceProvider services,Guid device,byte[] bytes,CancellationToken ct)
    {
        using var identity=System.Security.Principal.WindowsIdentity.GetCurrent();
        var principal=new System.Security.Principal.WindowsPrincipal(identity);
        if(!services.GetRequiredService<IHostEnvironment>().IsDevelopment() ||
            !principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator) ||
            identity.User==null || device==Guid.Empty) throw new LicenseDenied();
        var pump=ActivatorUtilities.CreateInstance<DevicePump>(services);
        using(pump)
            await pump.WithExchange((exchange,_,_,_,_)=>exchange.ReplaceHikvision(services.GetRequiredService<IDataProtectionProvider>(),
                device,bytes,identity.User.Value,ct),ct);
    }
    public static void Register(IServiceCollection services, IConfiguration settings, IHostEnvironment environment)
    {
        if (!environment.IsDevelopment() || !settings.GetValue<bool>("Devices:Simulator") ||
            !settings.GetValue<bool>("Devices:Persistent")) return;
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        services.AddDataProtection().SetApplicationName("Gymvoryn.Local").ProtectKeysWithDpapi();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<OfflineLicenses>();
        services.AddHostedService<DevicePump>();
    }
}

[SupportedOSPlatform("windows")]
internal sealed class DevicePump(IConfiguration config, OfflineLicenses licensing, ILogger<DevicePump> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var failures = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Poll(ct);
                failures = 0;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception)
            {
                logger.LogWarning("Development device exchange unavailable. Pending scans retained.");
                failures = Math.Min(8, failures + 1);
            }
            var seconds = Math.Clamp(config.GetValue("Devices:IntervalSeconds", 60), 15, 600);
            await Task.Delay(TimeSpan.FromSeconds(Math.Max(seconds, (1 << failures) + Random.Shared.NextDouble())), ct);
        }
    }

    internal async Task WithExchange(Func<DeviceExchange,string,Binding,ECDsa,LicenseScope,Task> action,CancellationToken ct)
    {
        var connection = config.GetConnectionString("LocalDatabase") ?? throw new LicenseDenied();
        if (new NpgsqlConnectionStringBuilder(connection).Username != "gym_local") throw new LicenseDenied();
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync(ct);
        await using var read = new NpgsqlCommand("SELECT tenant_id,installation_id,key_name,public_key FROM public.local_binding", db);
        await using var row = await read.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct)) throw new LicenseDenied();
        var tenant = row.GetGuid(0);
        var installation = row.GetGuid(1);
        var alias = row.GetString(2);
        var pub = row.GetString(3);
        if (!alias.StartsWith("Gymvoryn-", StringComparison.Ordinal)) throw new LicenseDenied();
        await row.CloseAsync();
        await db.CloseAsync();
        using var handle = CngKey.Open(alias, CngProvider.MicrosoftSoftwareKeyStorageProvider);
        if (handle.IsMachineKey || handle.ExportPolicy != CngExportPolicies.None) throw new LicenseDenied();
        using var key = new ECDsaCng(handle);
        if (CommercialSignature.Public(key) != pub) throw new LicenseDenied();
        var scope = await Run(connection, new Binding(tenant, installation, Guid.Empty, 0), true,
            (ctx, token) => ctx.Installations.Where(x => x.Id == installation)
                .Select(x => new Binding(tenant, installation, x.BranchId, x.Version)).SingleAsync(token), ct);
        var binding = new LicenseScope(tenant, installation, scope.Branch, scope.Generation, CommercialSignature.Thumbprint(pub));
        var grant = await licensing.Check(connection, binding, ct) ?? throw new LicenseDenied();
        var exchange = new DeviceExchange(connection, grant, key, TimeProvider.System);
        await action(exchange,connection,scope,key,binding);
    }

    private Task Poll(CancellationToken ct) => WithExchange(async (exchange,connection,scope,key,binding) =>
    {
        if (!Uri.TryCreate(config["Activation:CloudOrigin"], UriKind.Absolute, out var uri) ||
            uri.Scheme != "https" || uri.UserInfo != "" || uri.PathAndQuery != "/" || uri.Fragment != "") throw new LicenseDenied();
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(15) };
        var transport = new Transport(client, scope, key);
        try
        {
            foreach (var item in config.GetSection("Devices:Fixtures").GetChildren().Take(32))
            {
                try
                {
                    var device = item.GetValue<Guid>("Device");
                    var port = new DeviceSimulator { Profile = item.GetValue<SyntheticProfile>("Profile") };
                    foreach (var scan in item.GetSection("Events").Get<Scan[]>()?.Take(10000) ?? []) port.Emit(scan);
                    await port.ExecuteAsync(new(DeviceAction.Connect), ct);
                    var now = TimeProvider.System.GetUtcNow();
                    await exchange.Schedule(new Probe(device, Guid.NewGuid(), DeviceAction.Health, now, now.AddMinutes(2)), ct);
                    await exchange.Process(device, port, ct);
                    // Only explicitly append-only synthetic histories have stable offsets.
                    var incremental = item.GetValue<bool>("AppendOnly");
                    var offset = incremental ? await exchange.Position(device, ct) : 0;
                    var reply = await port.ExecuteAsync(new(DeviceAction.History, offset), ct);
                    if (reply is { Simulated: true, Result: DeviceResult.Ok, Events: { Count: > 0 } page })
                    {
                        if (incremental) await exchange.Commit(device, offset, page, true, ct);
                        else foreach (var scan in page) await exchange.Capture(device, scan, ct);
                    }
                }
                catch (Exception error) when (!ct.IsCancellationRequested && error is
                    LicenseDenied or InvalidDataException or InvalidOperationException or FormatException)
                {
                    logger.LogWarning("Simulator fixture rejected. Other devices will continue.");
                }
            }
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                try { await exchange.Tick(transport.Send, ct); }
                catch (HttpRequestException e) when (e.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
                {
                    await licensing.Deny(connection, binding, ct);
                    throw;
                }
            }
        }
    },ct);
}
