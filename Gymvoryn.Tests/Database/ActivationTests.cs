using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Gymvoryn.Application.Security;
using Gymvoryn.Domain.Organizations;
using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Gymvoryn.Tests.Database.IdentityTestHost;
using static Gymvoryn.Tests.Database.PostgresFixture;

namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests
{
    private const string MachineRoot = "/api/v1/installation/";

    private static async Task<string> SetupTarget(bool browser, bool sync=false,bool report=false,bool members=false)
    {
        var name = members ? "gymvoryn_members_test" : report ? "gymvoryn_report_test" : sync ? "gymvoryn_sync_test" : browser ? "gymvoryn_wizard_test" : "gymvoryn_setup_test";
        string Select(string purpose) => new NpgsqlConnectionStringBuilder(Connection(true, purpose)) { Database = name }.ConnectionString;
        var options = new DbContextOptionsBuilder<LocalDbContext>();
        StoreOptions.Configure(options, Select("MIGRATOR"), true);
        await using var db = new LocalDbContext(options.Options, new TenantGuard());
        await db.Database.OpenConnectionAsync();
        Assert.False(await db.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS(SELECT FROM pg_catalog.pg_tables WHERE schemaname='public') AS "Value"
            """).SingleAsync());
        await db.Database.CloseConnectionAsync();
        await db.Database.MigrateAsync();
        return Select("REGISTRY");
    }

    private async Task<(string Path, Guid Tenant, Guid Branch)> ActivationAdmin(IdentityTestHost host)
    {
        await host.LoginAs(fixture.ConsoleRoot ??= await host.Owner(null));
        var tenant = await NewGym();
        var prefix = Platform + "/tenants/" + tenant;
        var branch = Assert.Single((await host.Client.GetFromJsonAsync<SiteRow[]>(prefix + "/branches"))!);
        return (prefix + "/installations", tenant, branch.Id);
    }

    private static MachineProof Sign(Challenge challenge, ECDsa key)
    {
        var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        var signature = key.SignData(MachineCrypto.Payload(challenge, pub, "1.0"), HashAlgorithmName.SHA256);
        return new(challenge, pub, "1.0", Convert.ToBase64String(signature));
    }

    private static Task<HttpResponseMessage> SendMachine(HttpClient client, string operation, MachineProof proof)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, MachineRoot + operation);
        request.Headers.Authorization = new("Installation", Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(proof, JsonSerializerOptions.Web)));
        return client.SendAsync(request);
    }

    [PostgresFact]
    public async Task ActivationConcurrentProofReplayAndReplacement()
    {
        await using var h = await Start(platformFixture: fixture);
        var (path, tenant, branch) = await ActivationAdmin(h);
        var issued = await h.Post<Handoff>(path, new NewMachine(branch, "Desk"));
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new ChallengeRequest(tenant, issued.Id, Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()),
            "activate", issued.Code!.Split('.')[2]);
        var url = MachineRoot + "challenge";
        var wrong = await h.Client.PostAsJsonAsync(url, request with { TenantId = fixture.B.Id });
        Assert.False(wrong.IsSuccessStatusCode);
        var a = Sign(await h.Post<Challenge>(url, request), key);
        var b = Sign(await h.Post<Challenge>(url, request), key);
        var endpoint = MachineRoot + "activate";
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.PostAsJsonAsync(endpoint, a with { AppVersion = "2.0" })).StatusCode);
        var results = await Task.WhenAll(h.Client.PostAsJsonAsync(endpoint, a), h.Client.PostAsJsonAsync(endpoint, b));
        var snapshot = (await Assert.Single(results, r => r.IsSuccessStatusCode).Content.ReadFromJsonAsync<Snapshot>())!;
        Assert.Equal((tenant, branch, issued.Id), (snapshot.TenantId, snapshot.BranchId, snapshot.InstallationId));
        Assert.False((await h.Client.PostAsJsonAsync(endpoint, a)).IsSuccessStatusCode);
        Assert.False((await h.Client.PostAsJsonAsync(url, request)).IsSuccessStatusCode);
        await Rejected("42501", () => Sql(Environment.GetEnvironmentVariable("GYM_TEST_CONSOLE")!,
            """UPDATE public."SecurityEvents" SET "Action"='changed' WHERE "Subject"=$1""", issued.Id));
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync(path + "/" + issued.Id,
            new MachineAction("revoke", 1))).StatusCode);
        Assert.Throws<InstallationError>(() => LocalActivation.VerifySnapshot(snapshot, fixture.B.Id, issued.Id, branch, request.PublicKey));
        var health = Sign(await h.Post<Challenge>(url, request with { Purpose = "health", Code = null }), key);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendMachine(h.Client, "snapshot", health)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendMachine(h.Client, "health", health)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendMachine(h.Client, "health", health)).StatusCode);
        var idPath = path + "/" + issued.Id;
        var audit = await h.Client.GetStringAsync(idPath);
        Assert.Contains("installation.activate", audit);
        Assert.DoesNotContain(request.Code!, audit);
        var next = await h.Post<Handoff>(idPath, new MachineAction("rotate", 2));
        Assert.NotEqual(issued.Code, next.Code);
        Assert.False((await h.Client.PostAsJsonAsync(url, request with { Purpose = "health" })).IsSuccessStatusCode);
        using var replacementKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var rotated = request with { Code = next.Code!.Split('.')[2], PublicKey = Convert.ToBase64String(replacementKey.ExportSubjectPublicKeyInfo()) };
        var renewed = await h.Post<Snapshot>(endpoint, Sign(await h.Post<Challenge>(url, rotated), replacementKey));
        var stale = Sign(await h.Post<Challenge>(url, rotated with { Purpose = "snapshot", Code = null }), replacementKey);
        var replacement = await h.Post<Handoff>(idPath, new MachineAction("replace", renewed.Version));
        Assert.NotEqual(replacement.Id, issued.Id);
        Assert.False((await SendMachine(h.Client, "snapshot", stale)).IsSuccessStatusCode);
        Assert.False((await h.Client.PostAsJsonAsync(url, rotated with { Purpose = "health" })).IsSuccessStatusCode);
        await h.Post<Handoff>(path + "/" + replacement.Id, new MachineAction("revoke", 1));
        Assert.False((await h.Client.PostAsJsonAsync(url, request with
        {
            InstallationId = replacement.Id,
            Code = replacement.Code!.Split('.')[2]
        })).IsSuccessStatusCode);
    }

    [PostgresFact]
    public async Task ActivationExpirationAndAuthority()
    {
        await using var h = await Start(platformFixture: fixture);
        var (path, tenant, branch) = await ActivationAdmin(h);
        var machine = new NewMachine(branch, "Desk");
        Assert.False((await h.Client.PostAsJsonAsync(path, machine with { BranchId = Guid.NewGuid() })).IsSuccessStatusCode);
        var invitation = await h.Post<Handoff>(path, machine);
        var staffLogin = Credentials.Random();
        var staff = await h.Post<Invitation>(Platform + "/users", new Invite(staffLogin, "Test", "PlatformAdministrator"));
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new ChallengeRequest(tenant, invitation.Id, Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()),
            "activate", invitation.Code!.Split('.')[2]);
        var proof = Sign(await h.Post<Challenge>(MachineRoot + "challenge", request), key);
        h.Clock.Value = h.Clock.Value.AddSeconds(61);
        Assert.False((await h.Client.PostAsJsonAsync(MachineRoot + "activate", proof)).IsSuccessStatusCode);
        var status = Platform + "/tenants/" + tenant + "/status";
        Assert.True((await h.Client.PostAsJsonAsync(status, new Transition(1, "suspend"))).IsSuccessStatusCode);
        Assert.False((await h.Client.PostAsJsonAsync(MachineRoot + "challenge", request)).IsSuccessStatusCode);
        Assert.True((await h.Client.PostAsJsonAsync(status, new Transition(2, "activate"))).IsSuccessStatusCode);
        h.Clock.Value = invitation.Expires!.Value;
        Assert.False((await h.Client.PostAsJsonAsync(MachineRoot + "challenge", request)).IsSuccessStatusCode);
        h.Bearer(null);
        await h.LoginAs(await h.Activate(null, staffLogin, staff));
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync(path, machine)).StatusCode);
        h.Bearer(null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.PostAsJsonAsync(path, machine)).StatusCode);
    }

    [PostgresFact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public async Task ActivationLocalRecoveryAndBinding()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        await using var h = await Start(platformFixture: fixture);
        var (path, tenant, branch) = await ActivationAdmin(h);
        var invitation = await h.Post<Handoff>(path, new NewMachine(branch, "Local"));
        var setup = await SetupTarget(false);
        var input = new LocalRequest("", invitation.Code!, null);
        var name = LocalActivation.KeyName(input.Invitation);
        try
        {
            h.Bearer(null);
            var first = await LocalActivation.Run(h.Client, setup, input, default);
            Assert.False(first.Bound);
            var resume = await LocalActivation.Run(h.Client, setup, input, default);
            Assert.Equal(first, resume);
            Assert.Equal(branch, first.BranchId);
            await Assert.ThrowsAsync<InstallationError>(() => LocalActivation.Run(h.Client, setup, input with { ConfirmBranch = Guid.NewGuid() }, default));
            var bind = input with { ConfirmBranch = branch };
            Assert.True((await LocalActivation.Run(h.Client, setup, bind, default)).Bound);
            Assert.True((await LocalActivation.Run(h.Client, setup, bind, default)).Bound);
            await Assert.ThrowsAsync<InstallationError>(() => LocalActivation.Run(h.Client, Connection(true, "REGISTRY"), bind, default));
            var store = new IdentityStore(new StoreSettings(true, setup, null));
            var verified = new BoundInstallationVerifier(store, tenant, h.Client, h.Clock);
            var proof = await verified.VerifyAsync(default);
            Assert.Equal(branch, proof!.BranchId);
            Assert.Equal(invitation.Id, proof.InstallationId);
            var agent = new OfflineProvisioning(store, h.Services.GetRequiredService<Credentials>(), h.Clock, verified);
            await agent.Provision(Guid.NewGuid(), Credentials.Random(), "Synthetic", "Trainer", Credentials.Random(),
                h.Clock.Value.AddHours(1), default);
            await using var db = new NpgsqlConnection(setup);
            await db.OpenAsync();
            await using var cmd = new NpgsqlCommand("SELECT tenant_id FROM public.local_binding", db);
            Assert.Equal(tenant, await cmd.ExecuteScalarAsync());
        }
        finally
        {
            if (CngKey.Exists(name)) { using var key = CngKey.Open(name); key.Delete(); }
        }
    }
}
