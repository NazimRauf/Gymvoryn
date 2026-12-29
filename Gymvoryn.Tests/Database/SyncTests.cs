using Gymvoryn.Application.Interfaces;
using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Sync;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Security.Cryptography;
using static Gymvoryn.Tests.Database.IdentityTestHost;
using static Gymvoryn.Tests.Database.PostgresFixture;

namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests
{
    [Fact]
    public void SyncRejectsUnsupportedScopeAndFields()
    {
        var scope = new Binding(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1);
        var edit = new Operation(Guid.NewGuid(), scope.Installation, scope.Branch, "branch", "update", 1, 1, 2, DateTimeOffset.UtcNow, null, "Site", "Street");
        Assert.True(Protocol.Valid(edit, scope));
        Assert.False(Protocol.Valid(edit with { Origin = Guid.NewGuid() }, scope));
        Assert.False(Protocol.Valid(edit with { Kind = "account" }, scope));
        Assert.False(Protocol.Valid(edit with { Schema = 2 }, scope));
        Assert.False(Protocol.Valid(edit with { Dependency = edit.Id }, scope));
        Assert.Throws<System.Text.Json.JsonException>(() => Protocol.Decode<Operation>(Protocol.Encode(edit)[..^1] + ",\"role\":\"admin\"}"));
    }

    [PostgresFact]
    public async Task SyncFeedSerializesDifferentBranchesAndRollsBackHead()
    {
        var tenant = await NewGym();
        await using var first = Create(tenant);
        // The isolation fixture intentionally caps its default pool at one connection.
        var independent = new NpgsqlConnectionStringBuilder(Connection(false)) { Pooling = false };
        await using var competitor = Protocol.Open(independent.ConnectionString,
            new Binding(tenant, Guid.Empty, Guid.Empty, 0), false);
        var second = (await AddBranch(first, "SECOND")).Id;
        async Task WriteOther(Gymvoryn.Infrastructure.Persistence.GymContext other, CancellationToken ct)
        {
            await other.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '400ms'", ct);
            await other.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public."Branches" SET "Name"='Second site',"Version"="Version"+1,"UpdatedAtUtc"=now() WHERE "Id"={second}
                """, ct);
        }
        await first.ExecuteAsync(async ct =>
        {
            await first.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public."Branches" SET "Name"='First site',"Version"="Version"+1,"UpdatedAtUtc"=now() WHERE "Id"<>{second}
                """, ct);
            var blocked = await Assert.ThrowsAsync<PostgresException>(() => competitor.ExecuteAsync(token => WriteOther(competitor, token)));
            Assert.Equal(PostgresErrorCodes.LockNotAvailable, blocked.SqlState);
        });
        await using var aborted = Create(tenant);
        await Assert.ThrowsAsync<InvalidOperationException>(() => aborted.ExecuteAsync(async ct =>
        {
            await WriteOther(aborted, ct);
            throw new InvalidOperationException("Simulated interruption");
        }));
        await using var retry = Create(tenant);
        await retry.ExecuteAsync(ct => WriteOther(retry, ct));
        await first.ExecuteAsync(async ct =>
        {
            var rows = await first.Database.SqlQueryRaw<long>("SELECT revision FROM public.sync_feed ORDER BY revision").ToArrayAsync(ct);
            Assert.Equal(new long[] { 1, 2 }, rows);
        });
    }

    [PostgresFact]
    public async Task SyncRoundTrip()
    {
        await using var h = await Start(platformFixture: fixture);
        var (path, tenant, branch) = await ActivationAdmin(h);
        var handoff = await h.Post<Handoff>(path, new NewMachine(branch, "Offline desk"));
        h.Bearer(null);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var ask = new ChallengeRequest(tenant, handoff.Id, Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()),
            "activate", handoff.Code!.Split('.')[2]);
        var c = await h.Post<Challenge>(MachineRoot + "challenge", ask);
        var snapshot = await h.Post<Snapshot>(MachineRoot + "activate", Sign(c, key));
        var setup = await SetupTarget(false, true);
        await LocalActivation.Bind(setup, snapshot, "Test only", default);
        var localConnection = new NpgsqlConnectionStringBuilder(Connection(true)) { Database = "gymvoryn_sync_test" }.ConnectionString;
        var scope = new Binding(tenant, handoff.Id, branch, snapshot.Version);
        var cloud = new Transport(h.Client, scope, key);
        var local = new LocalEngine(localConnection, scope);
        var before = await local.Position(default);
        var initial = await cloud.Send(new("bootstrap"), default);
        Assert.Equal(2, initial.Changes!.Length);
        await Assert.ThrowsAsync<InvalidDataException>(() => local.Import(before, initial with { Scope = scope with { Tenant = B } }, default));
        var malformed = initial with
        {
            Changes = [initial.Changes.Single(x => x.Branch == null),
                initial.Changes.Single(x => x.Branch == branch) with { Payload = "{}" }]
        };
        await Assert.ThrowsAsync<InvalidDataException>(() => local.Import(before, malformed, default));
        Assert.Equal(before, await local.Position(default));
        Assert.True(await local.Import(before, initial, default));
        Assert.Null(await local.Next(default));
        async Task Edit(string name, bool fail = false)
        {
            await local.Transaction(async (db, ct) =>
            {
                var row = await db.Branches.SingleAsync(ct);
                row.UpdateDetails(name, "Address");
                await ((IUnitOfWork)db).SaveChangesAsync(ct);
                if (fail) throw new InvalidOperationException();
                return true;
            }, default);
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => Edit("Rollback", true));
        Assert.Null(await local.Next(default));
        await Edit("Offline");
        var work = (await new LocalEngine(localConnection, scope).Next(default))!;
        var op = local.Upload(work);
        Assert.Equal("Offline", op.Name);
        var racing = await Task.WhenAll(cloud.Send(new("push", Operation: op), default),
            cloud.Send(new("push", Operation: op), default));
        var accepted = Assert.Single(racing, result => result.Result == "accepted");
        Assert.Equal(accepted.Version, Assert.Single(racing, result => result.Result == "duplicate").Version);
        Assert.Equal("accepted", accepted.Result);
        Assert.NotNull(await local.Next(default));
        var replay = await cloud.Send(new("push", Operation: op), default);
        Assert.Equal("duplicate", replay.Result);
        Assert.Equal(accepted.Version, replay.Version);
        Assert.Equal("rejected", (await cloud.Send(new("push", Operation: op with { Name = "Modified" }), default)).Result);
        Assert.Equal("rejected", (await cloud.Send(new("push", Operation: op with { Entity = Guid.NewGuid() }), default)).Result);
        Assert.True(await local.Finish(work, replay, default));
        Assert.Null(await local.Next(default));
        await using (var db = Create(tenant))
        {
            await db.ExecuteAsync(async ct =>
            {
                (await db.Branches.SingleAsync(ct)).UpdateDetails("Cloud", "Remote road");
                await ((IUnitOfWork)db).SaveChangesAsync(ct);
            });
        }
        var position = await local.Position(default);
        var pull = await cloud.Send(new("pull", position.Cursor), default);
        Assert.Equal(2, pull.Changes!.Length);
        Assert.True(await local.Import(position, pull, default));
        Assert.Equal("Cloud", await local.Transaction((db, ct) => db.Branches.Select(x => x.Name).SingleAsync(ct), default));
        Assert.Null(await local.Next(default));
        Assert.Equal("complete", (await cloud.Send(new("ack", pull.Cursor), default)).Result);
        await using var retryHost = await Start(platformFixture: fixture);
        var reconnect = new Transport(retryHost.Client, scope, key);
        var disconnected = new Cycle(localConnection, scope, (_, _) => throw new HttpRequestException());
        await Edit("Pending offline");
        await Assert.ThrowsAsync<HttpRequestException>(() => disconnected.Tick(default));
        for (int outage = 0; outage < 2; outage++)
        {
            await local.Transaction(async (db, ct) => await db.Database.ExecuteSqlRawAsync(
                """UPDATE public."Outbox" SET "RetryAtUtc"=NULL WHERE issue='retry'""", ct), default);
            await Assert.ThrowsAsync<HttpRequestException>(() => disconnected.Tick(default));
        }
        var delayed = (await local.Next(default))!;
        Assert.Equal(3, delayed.Attempts);
        Assert.NotNull(delayed.Retry);
        Assert.Equal("retry", delayed.Issue);
        await using (var db = Create(tenant))
        {
            await db.ExecuteAsync(async ct =>
            {
                (await db.Branches.SingleAsync(ct)).UpdateDetails("Concurrent cloud", "Another road");
                await ((IUnitOfWork)db).SaveChangesAsync(ct);
            });
        }
        await local.Transaction(async (db, ct) => await db.Database.ExecuteSqlRawAsync(
            """UPDATE public."Outbox" SET "RetryAtUtc"=NULL WHERE issue='retry'""", ct), default);
        var cycle = new Cycle(localConnection, scope, reconnect.Send);
        Assert.False(await cycle.Tick(default));
        Assert.Equal("conflict", (await local.Next(default))!.Issue);
        Assert.Equal("Pending offline", await local.Transaction((db, ct) => db.Branches.Select(x => x.Name).SingleAsync(ct), default));
        await using var ownerHost = await Start();
        var owner = await ownerHost.Owner(tenant);
        await ownerHost.LoginAs(owner);
        var json = await ownerHost.Client.GetStringAsync(Gym + "/gym/sync");
        using var reports = System.Text.Json.JsonDocument.Parse(json);
        var review = reports.RootElement.EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == handoff.Id);
        Assert.Contains("Concurrent cloud", review.GetProperty("details").GetString());
        var command = new Control("cloud", review.GetProperty("fingerprint").GetString());
        Assert.True((await System.Net.Http.Json.HttpClientJsonExtensions.PostAsJsonAsync(ownerHost.Client,
            Gym + "/gym/sync/" + handoff.Id, command)).IsSuccessStatusCode);
        Assert.False(await cycle.Tick(default));
        Assert.Null(await local.Next(default));
        Assert.Equal("Concurrent cloud", await local.Transaction((db, ct) => db.Branches.Select(x => x.Name).SingleAsync(ct), default));
        Assert.True(await cycle.Tick(default));
        var original = h.Clock.Value;
        try
        {
            h.Clock.Value = original.AddDays(8);
            Assert.Equal("bootstrap-required", (await cloud.Send(new("pull", pull.Cursor), default)).Result);
        }
        finally { h.Clock.Value = original; }
    }
}
