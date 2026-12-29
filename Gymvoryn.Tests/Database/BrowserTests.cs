using System.Diagnostics;
using System.Net.Http.Json;
using Gymvoryn.Sync;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using static Gymvoryn.Tests.Database.PostgresFixture;

namespace Gymvoryn.Tests.Database;

public sealed class BrowserFactAttribute : FactAttribute
{
    public BrowserFactAttribute()
    {
        if (!Enabled || Environment.GetEnvironmentVariable("GYM_BROWSER") != "1")
            Skip = "Requires the isolated PostgreSQL fixture, built portals, Chrome and GYM_BROWSER=1.";
    }
}

public sealed partial class PostgresTests
{
    [BrowserFact]
    public Task BrowserGym() => RunBrowser(false);

    [BrowserFact]
    public Task BrowserConsole() => RunBrowser(true);

    private async Task RunBrowser(bool platform)
    {
        var repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../.."));
        var project = platform ? "Gymvoryn.SuperAdmin" : "Gymvoryn.Web";
        var console = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("GYM_TEST_CONSOLE"));
        if (console.Host != "127.0.0.1" || console.Database != "gymvoryn_cloud_test" || console.Username != "gym_console")
            throw new InvalidOperationException("An isolated test console is required.");

        using var key = RSA.Create(2048);
        var certificateRequest = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        certificateRequest.CertificateExtensions.Add(names.Build());
        using var generated = certificateRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(15));
        // Windows Schannel needs a user key handle. Dispose it with the isolated server.
        using var certificate = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx), null);
        using var licenseSigner=new TemporarySigner();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            WebRootPath = Path.Combine(repo, project, "dist")
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, listener => listener.UseHttps(certificate)));
        builder.Services.AddCloudStore(Connection(false));
        builder.Services.AddGymIdentity(false, Connection(false), console.ConnectionString);
        builder.Services.AddSingleton<IDataProtectionProvider>(platform ? fixture.ConsoleKeys : new EphemeralDataProtectionProvider());
        var time = platform ? fixture.ConsoleTime : new ManualTime();
        builder.Services.AddSingleton<TimeProvider>(time);
        builder.Services.AddSingleton<ILicenseKey>(licenseSigner);
        builder.Configuration["GymFinance:CashPosting"]="true";
        await using var app = builder.Build();
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseGymIdentity(false);
        Gymvoryn.Sync.Hosting.MapCloudSync(app);
        app.MapGet("/health/live", () => Microsoft.AspNetCore.Http.Results.Ok()).AllowAnonymous();
        app.MapGet("/health/ready", async (Microsoft.AspNetCore.Http.HttpContext http) =>
            await Registration.IsReadyAsync<CloudDbContext>(http.RequestServices, http.RequestAborted)
                ? Microsoft.AspNetCore.Http.Results.Ok() : Microsoft.AspNetCore.Http.Results.StatusCode(503)).AllowAnonymous();
        await app.StartAsync();
        await using var scope = app.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
        Guid? tenant = platform ? null : await NewGym();
        await using var reporting=await IdentityTestHost.Start(platformFixture:fixture,signer:licenseSigner);
        using var syncKey=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Cycle? cycle=null;
        Guid? deviceInstallation = null, deviceBranch = null;
        if(tenant is Guid gym)
        {
            await reporting.LoginAs(fixture.ConsoleRoot??=await reporting.Owner(null));
            var commercial=IdentityTestHost.Platform+"/billing/";
            await reporting.Post<Gymvoryn.Billing.Plan>(commercial+"plans",ExamplePlan() with {Code="OWNER",Name="Owner test plan",Features=["reports","branches","installations","staff","settings","members","memberships","finance","devices","attendance"]});
            await reporting.Post<Gymvoryn.Billing.Statement>(commercial+"accounts/"+gym,
                new Gymvoryn.Billing.Command("trial",Guid.NewGuid(),0,Monthly() with {Code="OWNER"}));
            await reporting.Post<Gymvoryn.Billing.Statement>(commercial+"accounts/"+gym,
                new Gymvoryn.Billing.Command("renew",Guid.NewGuid(),1));
            var path=IdentityTestHost.Platform+"/tenants/"+gym;
            var branch=Assert.Single((await reporting.Client.GetFromJsonAsync<SiteRow[]>(path+"/branches"))!);
            var desk=await reporting.Post<Handoff>(path+"/installations",new NewMachine(branch.Id,"Reception PC"));
            deviceInstallation = desk.Id;
            deviceBranch = branch.Id;
            reporting.Bearer(null);
            var ask=new ChallengeRequest(gym,desk.Id,Convert.ToBase64String(syncKey.ExportSubjectPublicKeyInfo()),
                "activate",desk.Code!.Split('.')[2]);
            var c=await reporting.Post<Challenge>(MachineRoot+"challenge",ask);
            var snapshot=await reporting.Post<Snapshot>(MachineRoot+"activate",Sign(c,syncKey));
            await LocalActivation.Bind(await SetupTarget(false,report:true),snapshot,"Test only",default);
            var runtime=new NpgsqlConnectionStringBuilder(Connection(true)){Database="gymvoryn_report_test"}.ConnectionString;
            var binding=new Binding(gym,desk.Id,branch.Id,snapshot.Version);
            await reporting.LoginAs(fixture.ConsoleRoot!);
            var route=IdentityTestHost.Platform+"/licenses/"+gym;
            await reporting.Post<object>(route,new LicenseControl(0,"policy",Policy:new(2,20,0,true,true,3,["reports","branches","installations","staff","settings","members","memberships","finance","devices","attendance"])));
            await reporting.Post<object>(route,new LicenseControl(1,"approve",desk.Id));
            reporting.Bearer(null);
            await new Transport(reporting.Client,binding,syncKey).Refresh(default);
            cycle=new Cycle(runtime,binding,new Transport(reporting.Client,binding,syncKey).Send);
            Assert.True(await cycle.Tick(default));
        }
        Enrolled user;
        if (platform && fixture.ConsoleRoot is { } existing)
            user = existing;
        else
        {
            var account = Credentials.Random();
            var invite = await identity.Bootstrap(tenant ?? Guid.Empty, account, platform ? "Alex Morgan" : "Sam Rivera", default);
            var enrollment = new Enrollment(tenant, invite.UserId, invite.Token);
            var seed = await identity.Enroll(platform, enrollment, default);
            user = new Enrolled(tenant, account, Credentials.Random(), invite.UserId, seed, []);
            var codes = await identity.Activate(platform, new Activation(enrollment, user.Password, user.Code(time)), default);
            if (platform) fixture.ConsoleRoot = user with { Recovery = codes };
        }
        var login = user.Login;
        time.Value = time.Value.AddSeconds(31);

        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = Path.Combine(repo, "Gymvoryn.Web"),
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add("tests/browser.mjs");
        foreach (var name in start.Environment.Keys.Where(n => n.StartsWith("GYM_") || n.StartsWith("PG") ||
                     n.StartsWith("ConnectionStrings", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(name);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new
        {
            platform, tenant, deviceInstallation, deviceBranch, login, password = user.Password, code = user.Code(time),
            origin = app.Urls.Single(), ca = certificate.ExportCertificatePem()
        }));
        process.StandardInput.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try { await process.WaitForExitAsync(timeout.Token); }
        finally { if (!process.HasExited) process.Kill(true); }
        Assert.True(process.ExitCode == 0, (await output) + (await errors));
        if(cycle!=null)
        {
            Assert.False(await cycle.Tick(default));
            Assert.True(await cycle.Tick(default));
        }
        await app.StopAsync();
    }
}
