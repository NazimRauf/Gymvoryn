using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Licensing;
using Gymvoryn.Sync;
using System.Net.Http.Json;
using System.Security.Cryptography;
using static Gymvoryn.Tests.Database.IdentityTestHost;
using static Gymvoryn.Tests.Database.PostgresFixture;
using static Gymvoryn.Licensing.CommercialSignature;
namespace Gymvoryn.Tests.Database;

internal sealed class TemporarySigner : ILicenseKey, IDisposable
{
    private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public ECDsa Open() => ECDsa.Create(key.ExportParameters(true));
    public void Dispose() => key.Dispose();
}

public sealed partial class PostgresTests
{
    [PostgresFact]
    public async Task LicenseCapacityAndHistoryIsolation()
    {
        await using var admin = await Start(platformFixture: fixture);
        var (_, tenant, _) = await ActivationAdmin(admin);
        var path = Platform + "/licenses/" + tenant;
        await admin.Post<Gymvoryn.Billing.Plan>(Platform + "/billing/plans", ExamplePlan() with { Code = "STAFF", Staff = 1, Features = ["staff"] });
        await admin.Post<Gymvoryn.Billing.Statement>(Platform + "/billing/accounts/" + tenant, new Gymvoryn.Billing.Command("trial", Guid.NewGuid(), 0, Monthly() with { Code = "STAFF" }));
        await admin.Post<object>(path, new LicenseControl(0, "policy", Policy: new(4, 10, 0, true, true, 3, ["staff"])));
        await using var owner = await Start();
        await owner.LoginAs(await owner.Owner(tenant));
        var attempts = await Task.WhenAll(Enumerable.Range(0, 2).Select(i => owner.Client.PostAsJsonAsync(Gym + "/users", new Invite(Credentials.Random(), "Coach " + i, "Trainer"))));
        Assert.Single(attempts, r => r.IsSuccessStatusCode);
        Assert.Single(attempts, r => r.StatusCode == System.Net.HttpStatusCode.Forbidden);
        Assert.False((await owner.Client.GetAsync(path)).IsSuccessStatusCode);
        var exported = await owner.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(Gym + "/gym/licenses/export");
        Assert.Single(exported.GetProperty("branches").EnumerateArray());
        await using var other = await Start();
        await other.LoginAs(await other.Owner(await NewGym()));
        var report = await other.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(Gym + "/gym/licenses");
        Assert.Equal(0, report.GetProperty("revision").GetInt64());
        var denied = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Sql(Environment.GetEnvironmentVariable("GYM_TEST_CONSOLE")!,
            "DELETE FROM public.license_events WHERE tenant=$1", tenant));
        Assert.Equal("42501", denied.SqlState);
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("signature")]
    [InlineData("payload")]
    [InlineData("unknown")]
    [InlineData("tenant")]
    [InlineData("installation")]
    [InlineData("branch")]
    [InlineData("binding")]
    [InlineData("generation")]
    [InlineData("expired")]
    [InlineData("regression")]
    [InlineData("rollback")]
    [InlineData("rotation")]
    public void LicenseVerification(string mode)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var next = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var now = DateTimeOffset.UtcNow;
        var id = Thumbprint(Public(key));
        var scope = new LicenseScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, Thumbprint(Public(next)));
        var lease = new Lease(Guid.NewGuid(), 1, Issuer, Audience, id, scope, 2, Guid.NewGuid(), 1, "TEST", 1, now.AddDays(-1), now.AddDays(1),
        now, now.AddMinutes(15), now.AddHours(1), now.AddHours(1), new(2, 2, 2, 2, 2), ["reports"], true);
        var token = CommercialSignature.Sign(lease, key);
        var pins = new Dictionary<string, string> { { id, Public(key) } };
        switch (mode)
        {
            case "valid":
                var valid = Verify(token, pins, scope, now, 2, now);
                Assert.True(valid.Allows("reports", now));
                Assert.False(valid.Allows("finance", now));
                Assert.False(valid.Allows("reports", lease.Expires));
                Assert.True(valid.CanRead(lease.Expires));
                return;
            case "rotation":
                using (var rotated = ECDsa.Create(ECCurve.NamedCurves.nistP256))
                {
                    var kid = Thumbprint(Public(rotated)); pins.Add(kid, Public(rotated));
                    var renewal = CommercialSignature.Sign(lease with { Serial = 3, KeyId = kid }, rotated);
                    Assert.Equal(3, Verify(renewal, pins, scope, now, 2, now).Serial);
                    pins.Remove(id);
                }
                break;
            case "signature": token = token[..^4] + "!!!!"; break;
            case "payload": token = token.Split('.')[0] + ".e30." + token.Split('.')[2]; break;
            case "unknown": pins.Clear(); break;
            case "tenant": scope = scope with { Tenant = Guid.NewGuid() }; break;
            case "installation": scope = scope with { Installation = Guid.NewGuid() }; break;
            case "branch": scope = scope with { Branch = Guid.NewGuid() }; break;
            case "generation": scope = scope with { Generation = 2 }; break;
            case "binding": scope = scope with { Fingerprint = id }; break;
            case "expired": now = lease.Expires; break;
        }
        Assert.Throws<LicenseDenied>(() => Verify(token, pins, scope, now, mode == "rollback" ? 3 : 2, mode == "regression" ? now.AddMinutes(1) : lease.Issued));
    }

    [PostgresFact]
    public async Task LicenseIssuanceAndRevocation()
    {
        using var signer = new TemporarySigner();
        await using var h = await Start(platformFixture: fixture, signer: signer);
        var (path, t, b) = await ActivationAdmin(h);
        var handoff = await h.Post<Handoff>(path, new NewMachine(b, "License desk"));
        h.Bearer(null);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var challenge = await h.Post<Challenge>(MachineRoot + "challenge", new ChallengeRequest(t, handoff.Id, Public(key), "activate", handoff.Code!.Split('.')[2]));
        var snapshot = await h.Post<Snapshot>(MachineRoot + "activate", Sign(challenge, key));
        var scope = new Binding(t, handoff.Id, b, snapshot.Version);
        var cloud = new Transport(h.Client, scope, key);
        await Assert.ThrowsAsync<HttpRequestException>(() => cloud.Refresh(default));
        await h.LoginAs(fixture.ConsoleRoot!);
        var route = Platform + "/licenses/" + t;
        await h.Post<object>(route, new LicenseControl(0, "policy", Policy: new(4, 10, 0, true, true, 3, ["reports"])));
        await h.Post<object>(route, new LicenseControl(1, "approve", handoff.Id));
        await h.Post<Gymvoryn.Billing.Plan>(Platform + "/billing/plans", ExamplePlan() with { Code = "LEASE" });
        await h.Post<Gymvoryn.Billing.Statement>(Platform + "/billing/accounts/" + t, new Gymvoryn.Billing.Command("trial", Guid.NewGuid(), 0, Monthly() with { Code = "LEASE" }));
        h.Bearer(null);
        var token = (await cloud.Refresh(default)).Token;
        using var verifier = signer.Open();
        var pub = Public(verifier);
        var pins = new Dictionary<string, string> { { Thumbprint(pub), pub } };
        var lease = Verify(token, pins, new(t, handoff.Id, b, snapshot.Version, Thumbprint(Public(key))), h.Clock.Value, 0, DateTimeOffset.MinValue);
        Assert.Equal(3, lease.Serial);
        Assert.Equal("LEASE", lease.Plan);
        await h.LoginAs(fixture.ConsoleRoot!);
        await h.Post<object>(route, new LicenseControl(3, "revoke", handoff.Id));
        h.Bearer(null);
        await Assert.ThrowsAsync<HttpRequestException>(() => cloud.Refresh(default));
    }
}
