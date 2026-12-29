using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using static Gymvoryn.Sync.Protocol;

namespace Gymvoryn.Sync;

internal sealed class Cycle(string connection, Binding scope, Func<Transfer, CancellationToken, Task<Reply>> send)
{
    private readonly LocalEngine local = new(connection, scope);
    private sealed record Counts(int Pending, int Failed, int Conflicts, string? Error);
    private sealed record Conflict(Guid Id, string Payload, string? Competing);

    private async Task<Review?> Inspect(DatabaseFacade sql, CancellationToken ct)
    {
        var rows = await sql.SqlQuery<Conflict>($"""
            SELECT "OperationId" AS "Id",payload::text AS "Payload",competing::text AS "Competing"
            FROM public."Outbox" WHERE "EntityId"={scope.Branch} AND payload IS NOT NULL
                AND "State"<>4 AND issue IS DISTINCT FROM 'superseded' ORDER BY "EntityVersion"
            """).ToArrayAsync(ct);
        if (rows.Length == 0 || rows[0].Competing is not string json) return null;
        var change = Decode<Change>(json);
        return new(rows[0].Id, rows[^1].Id, change.Version, Decode<Site>(rows[^1].Payload), Decode<Site>(change.Payload));
    }

    internal async Task<bool> Tick(CancellationToken ct)
    {
        var position = await local.Position(ct);
        if (position.Cursor != null)
        {
            for (int n = 0; n < 2; n++)
            {
                var pending = await local.Next(ct);
                if (pending == null || pending.Issue is "conflict" or "rejected" || pending.Retry > DateTimeOffset.UtcNow) break;
                Reply result;
                try { result = await send(new("push", Operation: local.Upload(pending)), ct); }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
                {
                    if (!ct.IsCancellationRequested) await local.Finish(pending, new(scope, "retry"), ct);
                    throw;
                }
                if (!await local.Finish(pending, result, ct)) return false;
                if ((result.Prior ?? result.Result) != "accepted") break;
            }
        }
        position = await local.Position(ct);
        var page = await send(position.Cursor == null ? new("bootstrap") : new("pull", position.Cursor), ct);
        if (page.Result == "bootstrap-required") page = await send(new("bootstrap"), ct);
        if (!await local.Import(position, page, ct)) return false;
        var ack = await local.Transaction(async (db, token) =>
        {
            var counts = await db.Database.SqlQuery<Counts>($"""
                SELECT count(*)::int AS "Pending",count(*) FILTER (WHERE issue='rejected')::int AS "Failed",
                    count(*) FILTER (WHERE issue='conflict')::int AS "Conflicts",max(issue) AS "Error"
                FROM public."Outbox" WHERE "State"<>4 AND payload IS NOT NULL AND issue IS DISTINCT FROM 'superseded'
                AND "EntityId"={scope.Branch}
                """).SingleAsync(token);
            return new Transfer("ack", page.Cursor, Pending: counts.Pending, Failed: counts.Failed, Conflicts: counts.Conflicts,
                Error: counts.Error, CommandId: position.Done, Review: counts.Conflicts > 0 ? await Inspect(db.Database, token) : null);
        }, ct);
        var reply = await send(ack, ct);
        if (reply.Scope != scope || reply.Result is not ("complete" or "acknowledged")) throw new InvalidDataException();
        await local.Transaction(async (db, token) =>
        {
            var sql = db.Database;
            if (reply.Command != null && reply.CommandId != position.Done) await Resolve(sql, reply, token);
            await sql.ExecuteSqlInterpolatedAsync($"""
                UPDATE public."Checkpoints" SET command_id=coalesce({reply.CommandId},command_id),
                    completed=CASE WHEN {reply.Result == "complete"} THEN now() ELSE completed END,issue={ack.Error},
                    pending={ack.Pending},failures={ack.Failed},conflicts={ack.Conflicts},contact=now()
                WHERE "InstallationId"={scope.Installation}
                """, token);
            return true;
        }, ct);
        return reply.Result == "complete" && reply.Command == null;
    }

    private async Task Resolve(DatabaseFacade sql, Reply reply, CancellationToken ct)
    {
        var (t, i, b, _) = scope;
        if (reply.Command == "retry")
        {
            await sql.ExecuteSqlInterpolatedAsync($"""
                UPDATE public."Outbox" SET "RetryAtUtc"=NULL WHERE "EntityId"={b} AND issue='retry' AND "State"=1
                """, ct);
            return;
        }
        if (reply.Command == "bootstrap")
        {
            await sql.ExecuteSqlInterpolatedAsync($"""
                UPDATE public."Checkpoints" SET cursor_token=NULL WHERE "InstallationId"={i}
                """, ct);
            return;
        }
        if (reply.Command == "run") return;
        await sql.ExecuteSqlInterpolatedAsync($"""
            SELECT "Id" FROM public."Branches" WHERE "TenantId"={t} AND "Id"={b} FOR UPDATE
            """, ct);
        var review = await Inspect(sql, ct);
        if (review == null || review.Operation != reply.Target) return;
        var hash = Digest(review);
        var retain = reply.Command == "local:" + hash;
        if (!retain && reply.Command != "cloud:" + hash) return;
        await sql.ExecuteSqlInterpolatedAsync($"""
            UPDATE public."Outbox" SET "State"=3,issue='superseded',
               history=history||jsonb_build_object('at',now(),'decision',{reply.Command})
            WHERE "EntityId"={b} AND "State"<>4 AND payload IS NOT NULL AND issue IS DISTINCT FROM 'superseded'
            """, ct);
        await sql.ExecuteSqlInterpolatedAsync($"""
            UPDATE public."Checkpoints" SET base_version={review.Version} WHERE "InstallationId"={i}
            """, ct);
        await sql.ExecuteSqlInterpolatedAsync($"SELECT set_config('gym.importing','yes',true)", ct);
        var chosen = retain ? review.Local : review.Cloud;
        await sql.ExecuteSqlInterpolatedAsync($"""
            UPDATE public."Branches" SET "Name"={chosen.Name},"Address"={chosen.Address},
                "Version"="Version"+1,"UpdatedAtUtc"=now() WHERE "Id"={b}
            """, ct);
        if (retain)
            await sql.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public."Outbox" ("TenantId","OperationId","EntityId","Kind","OriginInstallationId",
                    "EntityVersion","CloudRevision","SchemaVersion","CreatedAtUtc","State","Attempts",payload)
                SELECT {t},gen_random_uuid(),{b},2,{i},"Version",{review.Version},1,now(),1,0,{Encode(chosen)}::jsonb
                FROM public."Branches" WHERE "Id"={b}
                """, ct);
    }
}
