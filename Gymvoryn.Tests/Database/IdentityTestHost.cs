using System.Net;
using System.Net.Http.Json;
using Gymvoryn.Application.Security;
using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OtpNet;
using static Gymvoryn.Tests.Database.PostgresFixture;

namespace Gymvoryn.Tests.Database;

internal sealed class ManualTime : TimeProvider
{
    public DateTimeOffset Value { get; set; } = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Value;
}

internal sealed record Enrolled(Guid? Scope, string Login, string Password, Guid Id, string Seed, string[] Recovery)
{
    internal string Code(ManualTime clock) =>
        new Totp(Base32Encoding.ToBytes(Seed)).ComputeTotp(clock.Value.UtcDateTime);
}

internal sealed class IdentityTestHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    internal readonly ManualTime Clock = new();
    internal readonly HttpClient Client;
    internal IServiceProvider Services => _app.Services;
    internal const string Gym = "/api/v1";
    internal const string Platform = "/api/v1/platform";

    private IdentityTestHost(WebApplication app, ManualTime clock)
    {
        _app = app;
        Clock = clock;
        Client = app.GetTestClient();
        Client.BaseAddress = new Uri("https://localhost");
    }

    internal static async Task<IdentityTestHost> Start(bool local = false, IInstallationVerifier? verifier = null, PostgresFixture? platformFixture = null, ILicenseKey? signer = null, IOfflineStaffVerifier? staffVerifier = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseTestServer();
        builder.Services.AddOpenApi();
        var runtime = Connection(local);
        var console = Environment.GetEnvironmentVariable("GYM_TEST_CONSOLE");
        if (!local)
        {
            var settings = new Npgsql.NpgsqlConnectionStringBuilder(console);
            if (settings.Host != "127.0.0.1" || settings.Database != "gymvoryn_cloud_test" ||
                settings.Username != "gym_console") throw new InvalidOperationException("Test console login required.");
            builder.Services.AddCloudStore(runtime);
        }
        else builder.Services.AddLocalStore(runtime);
        builder.Services.AddGymIdentity(local, runtime, console);
        if(signer!=null) builder.Services.AddSingleton(signer);
        builder.Services.AddSingleton<IDataProtectionProvider>(platformFixture?.ConsoleKeys ?? new EphemeralDataProtectionProvider());
        var clock = platformFixture?.ConsoleTime ?? new ManualTime();
        builder.Services.AddSingleton<TimeProvider>(clock);
        if (verifier != null) builder.Services.AddSingleton(verifier);
        if (staffVerifier != null) builder.Services.AddSingleton(staffVerifier);
        var app = builder.Build();
        app.MapOpenApi();
        app.UseGymIdentity(local);
        if(!local) Gymvoryn.Sync.Hosting.MapCloudSync(app);
        await app.StartAsync();
        return new IdentityTestHost(app, clock);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    internal void Bearer(string? token) => Client.DefaultRequestHeaders.Authorization =
        token == null ? null : new("Bearer", token);

    internal async Task<T> Post<T>(string path, object body)
    {
        var response = await Client.PostAsJsonAsync(path, body);
        Assert.True(response.IsSuccessStatusCode, $"{path} failed with {response.StatusCode}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    internal async Task<Enrolled> Owner(Guid? scope)
    {
        await using var services = Services.CreateAsyncScope();
        var login = Credentials.Random();
        var invite = await services.ServiceProvider.GetRequiredService<IdentityService>()
            .Bootstrap(scope ?? Guid.Empty, login, scope is null ? "Alex Morgan" : "Owner", default);
        return await Activate(scope, login, invite);
    }

    internal async Task<Enrolled> Activate(Guid? scope, string login, Invitation invite)
    {
        var root = scope == null ? Platform : Gym;
        var enrollment = new Enrollment(scope, invite.UserId, invite.Token);
        var response = await Client.PostAsJsonAsync(root + "/auth/enroll", enrollment);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var seed = await response.Content.ReadAsStringAsync();
        var account = new Enrolled(scope, login, Credentials.Random(), invite.UserId, seed, []);
        var codes = await Post<string[]>(root + "/auth/activate",
            new Activation(enrollment, account.Password, account.Code(Clock)));
        Assert.Equal(8, codes.Distinct().Count());
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Client.PostAsJsonAsync(root + "/auth/enroll", enrollment)).StatusCode);
        return account with { Recovery = codes };
    }

    internal async Task<Ticket> LoginAs(Enrolled account)
    {
        Bearer(null);
        Clock.Value = Clock.Value.AddSeconds(31);
        var path = account.Scope == null ? Platform : Gym;
        var ticket = await Post<Ticket>(path + "/auth/login",
            new Login(account.Scope, account.Login, account.Password, account.Code(Clock)));
        Bearer(ticket.AccessToken);
        return ticket;
    }
}
