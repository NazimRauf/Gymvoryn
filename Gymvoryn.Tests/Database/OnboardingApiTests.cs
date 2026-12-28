using System.Net;
using System.Net.Http.Json;
using Gymvoryn.Domain.Organizations;
using Gymvoryn.Infrastructure.Identity;
using static Gymvoryn.Tests.Database.IdentityTestHost;

namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests
{
    [PostgresFact]
    public async Task OwnerInvitationExpiresAndSupportCannotProvision()
    {
        await using var host = await Start(platformFixture: fixture);
        var admin = fixture.ConsoleRoot ??= await host.Owner(null);
        await host.LoginAs(admin);
        var path = Platform + "/tenants";
        var login = Credentials.Random();
        var input = new GymRegistration(Guid.NewGuid(), Guid.NewGuid().ToString("N"),
            new GymInput("Gym", "test@example.org", "EUR", "Europe/Paris",
                new GymPreferences("Test", "+33 123456789", "Road", "Paris", "France")),
            new BranchInput("HQ", "Main", "Road", null), Credentials.Random(), "Owner");
        var issued = await host.Post<Registered>(path, input);
        var support = await host.Post<Invitation>(Platform + "/users", new Invite(login, "Support", "SupportOperator"));
        host.Bearer(null);
        var staff = await host.Activate(null, login, support);
        await host.LoginAs(staff);
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.PostAsJsonAsync(path, input)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.PostAsJsonAsync(path + "/" + issued.TenantId + "/status",
            new Transition(1, "close"))).StatusCode);
        host.Bearer(null);
        host.Clock.Value = host.Clock.Value.AddMinutes(31);
        var expired = new Enrollment(issued.TenantId, issued.Invitation.UserId, issued.Invitation.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.PostAsJsonAsync(Gym + "/auth/enroll", expired)).StatusCode);
    }

    [PostgresFact]
    public async Task ConsoleBranchReadRequiresTransactionScope()
    {
        await using var db = new Npgsql.NpgsqlConnection(Environment.GetEnvironmentVariable("GYM_TEST_CONSOLE"));
        await db.OpenAsync();
        await using var count = new Npgsql.NpgsqlCommand("SELECT count(\"Id\") FROM public.\"Branches\"", db);
        Assert.Equal(0L, (long)(await count.ExecuteScalarAsync())!);
        await using (var tx = await db.BeginTransactionAsync())
        {
            await using var scope = new Npgsql.NpgsqlCommand("SELECT set_config('gym.tenant_id',$1,true)", db, tx);
            scope.Parameters.AddWithValue(fixture.A.Id.ToString());
            await scope.ExecuteNonQueryAsync();
            Assert.True((long)(await count.ExecuteScalarAsync())! > 0);
            await tx.CommitAsync();
        }
        Assert.Equal(0L, (long)(await count.ExecuteScalarAsync())!);
    }

    [PostgresFact]
    public async Task RegistrationRollsBackOnInvalidBranchAndIssuesOneOwnerInvitation()
    {
        await using var host = await Start(platformFixture: fixture);
        var client = host.Client;
        var path = Platform + "/tenants";
        var input = new GymRegistration(Guid.NewGuid(), Guid.NewGuid().ToString("N"),
            new GymInput("Gym", "gym@example.org", "PKR", "Asia/Karachi",
                new GymPreferences("Owner", "+92 300 1234567", "Address", "City")),
            new BranchInput("MAIN", "Primary", "Address", null), Credentials.Random(), "Owner");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(path, input)).StatusCode);
        await host.LoginAs(fixture.ConsoleRoot ??= await host.Owner(null));
        var invalid = input with { Branch = input.Branch with { Phone = "invalid" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(path, invalid)).StatusCode);
        var result = await host.Post<Registered>(path, input);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path, input)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path,
            input with { OperationId = Guid.NewGuid(), Code = input.Code.ToLowerInvariant() })).StatusCode);
        var detail = path + "/" + result.TenantId;
        var list = await client.GetFromJsonAsync<System.Text.Json.JsonElement>(path + "?search=" + input.Code + "&status=4&page=1");
        Assert.Equal(1, list.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path + "?page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(path + "/statistics")).StatusCode);
        var edit = new EditGym(1, input.Gym with { Name = "Updated" });
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(detail + "/profile", edit)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(detail + "/profile", edit)).StatusCode);
        var foreign = await NewGym();
        var otherSites = await client.GetFromJsonAsync<SiteRow[]>(path + "/" + foreign + "/branches");
        var other = Assert.Single(otherSites!);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(detail + "/profile",
            new EditGym(2, input.Gym with { DefaultBranch = other.Id }))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(detail + "/branches/" + other.Id + "/status",
            new Transition(1, "close"))).StatusCode);
        var sites = detail + "/branches";
        var site = new EditSite(0, input.Branch with { Code = "SECOND" });
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(sites, site)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(sites, site)).StatusCode);
        var branches = await client.GetFromJsonAsync<SiteRow[]>(sites);
        var second = Assert.Single(branches!, x => x.Code == "SECOND");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(sites + "/" + second.Id,
            new EditSite(1, site.Branch with { Address = "Updated" }))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(sites + "/" + second.Id + "/status",
            new Transition(2, "suspend"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(detail + "/status", new Transition(2, "suspend"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(detail + "/status", new Transition(3, "activate"))).StatusCode);
        var profile = await client.GetStringAsync(detail);
        Assert.Contains("tenant.suspend", profile);
        Assert.Contains("tenant.activate", profile);
        host.Bearer(null);
        var owner = await host.Activate(result.TenantId, input.OwnerLogin, result.Invitation);
        await host.LoginAs(owner);
        var me = await client.GetFromJsonAsync<Principal>(Gym + "/auth/me");
        Assert.Equal(result.TenantId, me!.TenantId);
        Assert.Equal("GymOwner", me.Role);
        Assert.Equal(result.BranchId, Assert.Single(me.Branches));
        Assert.False((await client.PostAsJsonAsync(path, input)).IsSuccessStatusCode);
        var ownProfile = await client.GetFromJsonAsync<System.Text.Json.JsonElement>(Gym + "/gym");
        var ownGym = ownProfile.GetProperty("gym");
        Assert.True(ownGym.GetProperty("ownerActive").GetBoolean());
        Assert.Equal("Updated", ownGym.GetProperty("name").GetString());
        var ownerEdit = new EditGym(ownGym.GetProperty("version").GetInt64(),
            input.Gym with { Name = "Owner update", DefaultBranch = result.BranchId });
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Gym + "/gym/profile", ownerEdit)).StatusCode);
        Assert.Contains("Owner update", await client.GetStringAsync(Gym + "/gym"));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Gym + "/gym/branches/" + other.Id,
            new EditSite(1, input.Branch))).StatusCode);
        Assert.Equal(2, (await client.GetFromJsonAsync<SiteRow[]>(Gym + "/gym/branches"))!.Length);
        var closed = Gym + "/gym/branches/" + second.Id + "/status";
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(closed, new Transition(3, "close"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(closed, new Transition(4, "activate"))).StatusCode);
        var current = await client.GetFromJsonAsync<System.Text.Json.JsonElement>(Gym + "/gym");
        var version = current.GetProperty("gym").GetProperty("version").GetInt64();
        await host.LoginAs(fixture.ConsoleRoot!);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(detail + "/status",
            new Transition(version, "close"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(detail + "/status",
            new Transition(version + 1, "activate"))).StatusCode);
        var audit = await client.GetStringAsync(detail);
        Assert.Contains("tenant.close", audit);
        Assert.DoesNotContain(result.Invitation.Token, audit);
    }
}
