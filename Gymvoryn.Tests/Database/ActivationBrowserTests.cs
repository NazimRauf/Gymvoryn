using System.Diagnostics;
using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static Gymvoryn.Tests.Database.PostgresFixture;

namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests
{
    private sealed class OfflineHandler:HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
            =>throw new HttpRequestException("Synthetic outage");
    }

    private sealed class AlignedTime(DateTimeOffset origin):TimeProvider
    {
        private readonly long start=Stopwatch.GetTimestamp();
        internal TimeSpan Advance {get;set;}
        public override DateTimeOffset GetUtcNow()=>origin+Stopwatch.GetElapsedTime(start)+Advance;
    }

    [BrowserFact]
    [SupportedOSPlatform("windows")]
    public async Task BrowserActivation()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var root = Environment.GetEnvironmentVariable("GYM_WIZARD_DIST") ?? throw new InvalidOperationException("Build local portal first");
        var setup = await SetupTarget(true);
        await using var admin = await IdentityTestHost.Start(platformFixture: fixture);
        using var signer=new TemporarySigner();
        var (path, tenant, branch) = await ActivationAdmin(admin);
        var ticket=await admin.Post<Handoff>(path, new NewMachine(branch, "Reception PC"));
        var invitation=ticket.Code!;
        var alias = LocalActivation.KeyName(invitation);
        Assert.False(CngKey.Exists(alias));
        var secret = Credentials.Random();
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow.AddMinutes(15));
        using var tls = X509CertificateLoader.LoadPkcs12(cert.Export(X509ContentType.Pfx), null);
        var simulated = new AlignedTime(admin.Clock.Value);
        WebApplication Host(bool local)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = local ? root : null });
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, l => l.UseHttps(tls)));
            if (local) builder.Services.AddLocalStore(Connection(true));
            else builder.Services.AddCloudStore(Connection(false));
            builder.Services.AddGymIdentity(local, Connection(local), local ? null : Environment.GetEnvironmentVariable("GYM_TEST_CONSOLE"));
            builder.Services.AddSingleton<TimeProvider>(simulated);
            if(local)builder.Services.AddSingleton<Gymvoryn.Sync.OfflineLicenses>();
            else builder.Services.AddSingleton<ILicenseKey>(signer);
            var app = builder.Build();
            if(local)Gymvoryn.Sync.LeaseStatusRoute.MapLicenseStatus(app);
            if (local) { app.UseDefaultFiles(); app.UseStaticFiles(); }
            app.UseGymIdentity(local);
            if (!local) Gymvoryn.Sync.Hosting.MapCloudSync(app);
            app.MapGet("/health/live", () => Microsoft.AspNetCore.Http.Results.Ok()).AllowAnonymous();
            return app;
        }
        await using var cloud = Host(false);
        await cloud.StartAsync();
        await using var pc = Host(true);
        pc.Configuration["Activation:OperatorCode"] = secret;
        pc.Configuration["Activation:CloudOrigin"] = cloud.Urls.Single();
        pc.Configuration["ConnectionStrings:LocalSetup"] = setup;
        SocketsHttpHandler TrustTestCertificate() => new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            SslOptions = new System.Net.Security.SslClientAuthenticationOptions
            {
                CertificateChainPolicy = new X509ChainPolicy
                {
                    TrustMode = X509ChainTrustMode.CustomRootTrust,
                    CustomTrustStore = { tls }
                }
            }
        };
        LocalActivation.MapSetup(pc, TrustTestCertificate);
        await pc.StartAsync();
        try
        {
            var start = new ProcessStartInfo("node")
            {
                WorkingDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Gymvoryn.Web")),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardError = true
            };
            start.ArgumentList.Add("tests/activation.mjs");
            foreach (var k in start.Environment.Keys.Where(k => k.StartsWith("GYM_") || k.StartsWith("PG") ||
                k.StartsWith("ConnectionStrings", StringComparison.OrdinalIgnoreCase)).ToArray()) start.Environment.Remove(k);
            using var proc = Process.Start(start)!;
            var errors = proc.StandardError.ReadToEndAsync();
            await proc.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new
            {
                origin = pc.Urls.Single(),
                ca = tls.ExportCertificatePem(),
                invitation,
                secret
            }));
            proc.StandardInput.Close();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try { await proc.WaitForExitAsync(timeout.Token); }
            finally { if (!proc.HasExited) proc.Kill(true); }
            Assert.True(proc.ExitCode == 0, await errors);
            using var http = new HttpClient(TrustTestCertificate()) { BaseAddress = new Uri(cloud.Urls.Single()) };
            var runtime = new Npgsql.NpgsqlConnectionStringBuilder(Connection(true)) { Database = "gymvoryn_wizard_test" }.ConnectionString;
            await using (var competing = new Npgsql.NpgsqlConnection(new Npgsql.NpgsqlConnectionStringBuilder(runtime) { Pooling = false }.ConnectionString))
            {
                await competing.OpenAsync();
                await using var lease = new Npgsql.NpgsqlCommand("SELECT pg_advisory_lock(60248232)", competing);
                await lease.ExecuteNonQueryAsync();
                Assert.False(await Gymvoryn.Sync.SyncWorker.Once(runtime, http, default));
            }
            const string platform=IdentityTestHost.Platform;
            await admin.Post<Gymvoryn.Billing.Plan>(platform+"/billing/plans",ExamplePlan() with {Code="LOCAL"});
            await admin.Post<Gymvoryn.Billing.Statement>(platform+"/billing/accounts/"+tenant,
                new Gymvoryn.Billing.Command("trial",Guid.NewGuid(),0,Monthly() with {Code="LOCAL"}));
            var route=platform+"/licenses/"+tenant;
            await admin.Post<object>(route,new LicenseControl(0,"policy",Policy:new(2,5,0,true,false,2,["reports"])));
            await admin.Post<object>(route,new LicenseControl(1,"approve",ticket.Id));
            using var signing=signer.Open();
            pc.Configuration["Licensing:PublicKeys:0"]=Gymvoryn.Licensing.CommercialSignature.Public(signing);
            var cache=pc.Services.GetRequiredService<Gymvoryn.Sync.OfflineLicenses>();
            Assert.True(await Gymvoryn.Sync.SyncWorker.Once(runtime,http,default,cache));
            Assert.Equal("Verified",cache.Status().State);
            Assert.True(await Gymvoryn.Sync.SyncWorker.Once(runtime,http,default,cache));
            Assert.Equal("Verified",cache.Status().State);
            var first=cache.Status().Expires;
            simulated.Advance=TimeSpan.FromMinutes(6);
            using(var disconnected=new HttpClient(new OfflineHandler()){BaseAddress=http.BaseAddress})
            {
                await Assert.ThrowsAsync<HttpRequestException>(()=>Gymvoryn.Sync.SyncWorker.Once(runtime,disconnected,default,cache));
                Assert.Equal(first,cache.Status().Expires);
                Assert.Equal("Refresh pending",cache.Status().State);
            }
            Assert.True(await Gymvoryn.Sync.SyncWorker.Once(runtime,http,default,cache));
            Assert.True(cache.Status().Expires>first);
            simulated.Advance=TimeSpan.FromHours(4);
            Assert.Equal("Restricted",cache.Status().State);
            using var bound = CngKey.Open(alias);
            Assert.False(bound.IsMachineKey);
            Assert.Equal(CngExportPolicies.None, bound.ExportPolicy);
        }
        finally
        {
            await pc.StopAsync();
            await cloud.StopAsync();
            if (CngKey.Exists(alias)) { using var stored = CngKey.Open(alias); stored.Delete(); }
        }
    }
}
