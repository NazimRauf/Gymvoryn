using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Licensing;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using static Gymvoryn.Licensing.CommercialSignature;
using static Gymvoryn.Tests.Database.IdentityTestHost;
using static Gymvoryn.Tests.Database.PostgresFixture;
namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests
{
    private sealed class TestGrantCache : IOfflineStaffVerifier
    {
        internal StaffGrant? Grant;
        public Task<StaffGrant?> Current(CancellationToken ct) => Task.FromResult(Grant);
    }

    [PostgresFact]
    public async Task SignedStaffRevocationPersistsAcrossReconnect()
    {
        await using var db = Create(A, true);
        Guid branch = default;
        await db.ExecuteAsync(async ct => branch = (await db.Installations.SingleAsync(ct)).BranchId);
        var verifier = new TestVerifier(new(fixture.LocalOrigin, A, branch, 1, DateTimeOffset.UtcNow.AddHours(3)));
        var cache = new TestGrantCache();
        await using var host = await Start(true, verifier, staffVerifier: cache);
        var now = host.Clock.Value;
        using var signer = new TemporarySigner();
        using var key = signer.Open();
        var pub = Public(key);
        var kid = Thumbprint(pub);
        var pins = new Dictionary<string, string> { [kid] = pub };
        var scope = new LicenseScope(A, fixture.LocalOrigin, branch, 1, Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
        var end = now.AddHours(1);
        var terms = new Lease(Guid.NewGuid(), 1, Issuer, Audience, kid, scope, 1, Guid.NewGuid(), 1, "Test", 1,
            now, end, now, now.AddMinutes(15), end, end, new(1, 1, 10, 0, 1), ["members", "staff"], false);
        var lease = CommercialSignature.Verify(CommercialSignature.Sign(terms, key), pins, scope, now, 1, now);
        var signed = SignedStaffGrant.Create(lease, Guid.NewGuid(), Guid.NewGuid(), "Receptionist", now, 20, key);
        var setup = new IdentityStore(new StoreSettings(true, Connection(true, "REGISTRY"), null));
        var agent = new OfflineProvisioning(setup, host.Services.GetRequiredService<Credentials>(), host.Clock, verifier);
        var input = new Login(A, Credentials.Random(), Credentials.Random(), null);
        await agent.ProvisionAuthorized(signed, lease, pins, input.LoginName, "Example", input.Password, default);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.PostAsJsonAsync(Gym + "/auth/login", input)).StatusCode);
        cache.Grant = signed.Verify(lease, pins, now);
        var ticket = await host.Post<Ticket>(Gym + "/auth/login", input);
        host.Bearer(ticket.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync(Gym + "/auth/me")).StatusCode);
        Assert.False((await host.Client.GetAsync(Gym + "/gym/finance/operations?branch=" + branch + "&currency=PKR")).IsSuccessStatusCode);
        cache.Grant = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync(Gym + "/auth/me")).StatusCode);
        cache.Grant = signed.Verify(lease, pins, now);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync(Gym + "/auth/me")).StatusCode);
        host.Clock.Value = now.AddMinutes(20);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.PostAsJsonAsync(Gym + "/auth/login", input)).StatusCode);
    }
}
