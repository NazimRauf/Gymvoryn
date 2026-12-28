using System.Net;
using System.Net.Http.Json;
using Gymvoryn.Application.Security;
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
    private static async Task<Guid> NewGym()
    {
        var gym = NewTenant();
        await Seed(gym, false, Guid.NewGuid());
        return gym.Id;
    }

    [PostgresFact]
    public async Task IdentityMfaReplayRecoveryRefreshLogoutAndExpiry()
    {
        await using var host = await Start();
        var account = await host.Owner(await NewGym());
        var client = host.Client;
        var login = new Login(account.Scope, account.Login, account.Password, null);
        var path = Gym + "/auth/login";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(path, login)).StatusCode);
        const string wrongCode = "xxxxxx";
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync(path, login with { Code = wrongCode })).StatusCode);
        var ticket = await host.LoginAs(account);
        var principal = await client.GetFromJsonAsync<Principal>(Gym + "/auth/me");
        Assert.Equal(account.Id, principal!.UserId);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(path,
            login with { Code = account.Code(host.Clock) })).StatusCode);
        var next = await host.Post<Ticket>(Gym + "/auth/refresh", new { });
        Assert.NotEqual(ticket.AccessToken, next.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Gym + "/auth/me")).StatusCode);
        host.Bearer(next.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync(Gym + "/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Gym + "/auth/me")).StatusCode);
        var recovery = login with { Code = account.Recovery[0] };
        var recovered = await host.Post<Ticket>(path, recovery);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(path, recovery)).StatusCode);
        host.Bearer(recovered.AccessToken);
        host.Clock.Value = recovered.ExpiresUtc;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Gym + "/auth/me")).StatusCode);
    }

    [PostgresFact]
    public async Task IdentityDocumentationAndRecoveryRotationRequireAuthentication()
    {
        await using var host = await Start();
        var client = host.Client;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/openapi/v1.json")).StatusCode);
        var owner = await host.Owner(await NewGym());
        await host.LoginAs(owner);
        var spec = await client.GetStringAsync("/openapi/v1.json");
        Assert.Contains("/api/v1/auth/login", spec);
        Assert.Contains("/api/v1/platform/users", spec);
        Assert.DoesNotContain("protectedSeed", spec);
        Assert.DoesNotContain("passwordHash", spec);
        host.Clock.Value = host.Clock.Value.AddSeconds(31);
        var codes = await host.Post<string[]>(Gym + "/auth/recovery-codes",
            new RecoveryRequest(owner.Password, owner.Code(host.Clock)));
        Assert.Equal(8, codes.Distinct().Count());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Gym + "/auth/me")).StatusCode);
        var login = new Login(owner.Scope, owner.Login, owner.Password, owner.Recovery[0]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Gym + "/auth/login", login)).StatusCode);
        await host.Post<Ticket>(Gym + "/auth/login", login with { Code = codes[0] });
    }

    [PostgresFact]
    public async Task IdentityAdminResetAndManualLockInvalidateOldAccess()
    {
        await using var host = await Start();
        var gym = await NewGym();
        var admin = await host.Owner(gym);
        var session = await host.LoginAs(admin);
        var login = Credentials.Random();
        var invitation = await host.Post<Invitation>(Gym + "/users", new Invite(login, "Coach", "Trainer"));
        var staff = await host.Activate(gym, login, invitation);
        var staffTicket = await host.LoginAs(staff);
        var client = host.Client;
        (await client.PutAsJsonAsync(Gym + "/auth/profile", new Profile("New Name"))).EnsureSuccessStatusCode();
        Assert.Equal("New Name", (await client.GetFromJsonAsync<Principal>(Gym + "/auth/me"))!.Name);
        var path = Gym + "/users/" + staff.Id;
        host.Bearer(session.AccessToken);
        (await client.PostAsync(path + "/lock", null)).EnsureSuccessStatusCode();
        host.Bearer(staffTicket.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Gym + "/auth/me")).StatusCode);
        host.Bearer(session.AccessToken);
        (await client.PostAsync(path + "/unlock", null)).EnsureSuccessStatusCode();
        var reset = await host.Post<Invitation>(path + "/reset", new { });
        var replacement = await host.Activate(gym, login, reset);
        var old = new Login(gym, login, staff.Password, staff.Recovery[0]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Gym + "/auth/login", old)).StatusCode);
        await host.LoginAs(replacement);
    }

    [PostgresFact]
    public async Task IdentityFailedLoginsLockRevokeAndAudit()
    {
        await using var host = await Start();
        var gym = await NewGym();
        var owner = await host.Owner(gym);
        await host.LoginAs(owner);
        var client = host.Client;
        var input = new Login(gym, owner.Login, Credentials.Random(), null);
        for (var i = 0; i < 5; i++)
        {
            var response = await client.PostAsJsonAsync(Gym + "/auth/login", input);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.DoesNotContain(input.Password, await response.Content.ReadAsStringAsync());
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Gym + "/auth/me")).StatusCode);
        host.Clock.Value = host.Clock.Value.AddMinutes(1);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Gym + "/auth/login",
            input with { Password = owner.Password, Code = owner.Code(host.Clock) })).StatusCode);
        host.Clock.Value = host.Clock.Value.AddMinutes(16);
        await host.LoginAs(owner);
        var history = await client.GetStringAsync(Gym + "/auth/history");
        Assert.Contains("login.failed", history);
        Assert.DoesNotContain(owner.Login, history);
        (await client.PostAsJsonAsync(Gym + "/auth/change-password",
            new ChangePassword(owner.Password, Credentials.Random()))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Gym + "/auth/me")).StatusCode);
        await using var db = Create(gym);
        await db.ExecuteAsync(async ct =>
        {
            var events = await db.Database.SqlQueryRaw<string>("""SELECT "Action" AS "Value" FROM "SecurityEvents" """)
                .ToListAsync(ct);
            Assert.Contains("account.locked", events);
            Assert.Contains("password.changed", events);
            Assert.Contains("login.failed", events);
            Assert.Contains("login.success", events);
            Assert.Contains("sessions.revoked", events);
        });
        await Rejected("42501", () => Sql(Connection(false), """DELETE FROM "SecurityEvents" """));
        await Rejected("42501", () => Sql(Connection(false), """UPDATE "SecurityEvents" SET "Action"='other' """));
    }

    [PostgresFact]
    public async Task IdentityPlatformAndGymHaveIndependentBoundaries()
    {
        await using var host = await Start(platformFixture: fixture);
        var admin = fixture.ConsoleRoot ??= await host.Owner(null);
        await host.LoginAs(admin);
        var client = host.Client;
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Platform + "/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Gym + "/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Platform + "/users",
            new Invite(Credentials.Random(), "Test", "SuperAdmin"))).StatusCode);
        var staff = await host.Post<Invitation>(Platform + "/users",
            new Invite(Credentials.Random(), "Support", "SupportOperator"));
        Assert.NotEqual(Guid.Empty, staff.UserId);
        var owner = await host.Owner(await NewGym());
        await host.LoginAs(owner);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Platform + "/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Gym + "/users",
            new Invite(Credentials.Random(), "Test", "PlatformAdministrator"))).StatusCode);
        await Rejected("42501", () => Sql(Environment.GetEnvironmentVariable("GYM_TEST_CONSOLE")!,
            """SELECT * FROM "Branches" """));
        await using var db = Create(owner.Scope!.Value);
        await db.ExecuteAsync(async ct =>
        {
            var ids = await db.Database.SqlQueryRaw<Guid>("""SELECT "Id" AS "Value" FROM "Accounts" """).ToArrayAsync(ct);
            Assert.Equal(owner.Id, Assert.Single(ids));
        });
    }

    [PostgresFact]
    public async Task IdentityMembershipBranchAndRoleChecksApplyToDirectRequests()
    {
        await using var host = await Start();
        var gym = await NewGym();
        var owner = await host.Owner(gym);
        var client = host.Client;
        client.DefaultRequestHeaders.Add("X-TenantId", B.ToString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Gym + "/users")).StatusCode);
        var admin = await host.LoginAs(owner);
        var me = await client.GetFromJsonAsync<Principal>(Gym + "/auth/me?tenantId=" + B);
        Assert.Equal(gym, me!.TenantId);
        var branch = Assert.Single(me.Branches);
        await using var db = Create(B);
        var foreign = await AddBranch(db);
        var login = Credentials.Random();
        var invite = await host.Post<Invitation>(Gym + "/users", new Invite(login, "Employee", "Receptionist"));
        var employee = await host.Activate(gym, login, invite);
        var user = Gym + "/users/" + employee.Id;
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PutAsync(user + "/branches/" + foreign.Id + "?enabled=true", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(user + "/role",
            new Assignment("GymOwner", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Gym + "/roles",
            new RoleInput("Elevated", ["users.update"]))).StatusCode);
        var role = await host.Post<Guid>(Gym + "/roles", new RoleInput("Desk", ["branches.view"]));
        var session = await host.LoginAs(employee);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Gym + "/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Gym + "/branches/" + branch)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(user + "/role",
            new Assignment("GymOwner", null))).StatusCode);
        host.Bearer(admin.AccessToken);
        (await client.PutAsync(user + "/branches/" + branch + "?enabled=true", null)).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(user + "/role", new Assignment("Custom", role))).EnsureSuccessStatusCode();
        host.Bearer(session.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Gym + "/auth/me")).StatusCode);
        var current = await host.LoginAs(employee);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Gym + "/branches/" + branch)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Gym + "/branches/" + foreign.Id)).StatusCode);
        Assert.Equal("branches.view", Assert.Single(await client.GetFromJsonAsync<string[]>(Gym + "/auth/permissions") ?? []));
        host.Bearer(admin.AccessToken);
        (await client.PostAsync(user + "/deactivate", null)).EnsureSuccessStatusCode();
        host.Bearer(current.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Gym + "/auth/me")).StatusCode);
        host.Clock.Value = host.Clock.Value.AddMinutes(1);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Gym + "/auth/login",
            new Login(gym, login, employee.Password, employee.Code(host.Clock)))).StatusCode);
    }

    [PostgresFact]
    public async Task IdentitySuspendedTenantAndWrongTenantLoginFailClosed()
    {
        await using var host = await Start();
        var gym = await NewGym();
        var owner = await host.Owner(gym);
        await host.LoginAs(owner);
        var client = host.Client;
        host.Clock.Value = host.Clock.Value.AddMinutes(1);
        var input = new Login(B, owner.Login, owner.Password, owner.Code(host.Clock));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Gym + "/auth/login", input)).StatusCode);
        await Sql(Connection(false, "REGISTRY"), """
            UPDATE "Tenants" SET "Status"=2,"Version"="Version"+1,"UpdatedAtUtc"=now() WHERE "Id"=$1
            """, gym);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Gym + "/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Gym + "/auth/login",
            input with { TenantId = gym })).StatusCode);
    }

    private sealed class TestVerifier(InstallationProof proof) : IInstallationVerifier
    {
        public Task<InstallationProof?> VerifyAsync(CancellationToken ct) => Task.FromResult<InstallationProof?>(proof);
    }

    [PostgresFact]
    public async Task IdentityOfflineRequiresBoundVerifiedInstallationAndUnexpiredCache()
    {
        await using var db = Create(A, true);
        Guid branch = default;
        await db.ExecuteAsync(async ct => branch = (await db.Installations.SingleAsync(ct)).BranchId);
        var verifier = new TestVerifier(new(fixture.LocalOrigin, A, branch, 1, DateTimeOffset.UtcNow.AddHours(2)));
        await using var host = await Start(true, verifier);
        var setup = new IdentityStore(new StoreSettings(true, Connection(true, "REGISTRY"), null));
        var agent = new OfflineProvisioning(setup, host.Services.GetRequiredService<Credentials>(), host.Clock, verifier);
        var input = new Login(A, Credentials.Random(), Credentials.Random(), null);
        var deadline = host.Clock.Value.AddMinutes(5);
        await Assert.ThrowsAsync<AccessDenied>(() => agent.Provision(Guid.NewGuid(), input.LoginName,
            "Test", "GymOwner", input.Password, deadline, default));
        await agent.Provision(Guid.NewGuid(), input.LoginName, "Test", "Trainer", input.Password, deadline, default);
        await using var disabled = await Start(true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await disabled.Client.PostAsJsonAsync(Gym + "/auth/login", input)).StatusCode);
        var login = await host.Post<Ticket>(Gym + "/auth/login", input);
        host.Bearer(login.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync(Gym + "/branches/" + branch)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync(Platform + "/auth/me")).StatusCode);
        host.Clock.Value = deadline;
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync(Gym + "/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.PostAsJsonAsync(Gym + "/auth/login", input)).StatusCode);
    }
}
