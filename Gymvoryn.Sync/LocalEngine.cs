using Gymvoryn.Domain.Organizations;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Gymvoryn.Sync.Protocol;

namespace Gymvoryn.Sync;

internal sealed record Pending(Guid Id, string Payload, long Base, long Version, DateTimeOffset At, Guid? Dependency,
    int Attempts, DateTimeOffset? Retry, string? Issue);
internal sealed record Progress(long Revision, string? Cursor, long? Base, Guid? Done);
internal sealed class LocalEngine(string connection, Binding scope)
{
    internal Task<T> Transaction<T>(Func<GymContext, CancellationToken, Task<T>> action, CancellationToken ct) =>
        Run(connection, scope, true, async (db, token) =>
        {
            if (!await db.Installations.AnyAsync(x => x.Id == scope.Installation && x.BranchId == scope.Branch &&
                x.Version == scope.Generation && x.Status == InstallationStatus.Active, token)) throw new InvalidDataException();
            return await action(db, token);
        }, ct);

    internal Task<Progress> Position(CancellationToken ct) => Transaction(async (db, token) =>
        await db.Database.SqlQuery<Progress>($"""
          SELECT "CloudRevision" AS "Revision",cursor_token AS "Cursor",base_version AS "Base",command_id AS "Done"
          FROM public."Checkpoints" WHERE "InstallationId"={scope.Installation}
          """).SingleOrDefaultAsync(token) ?? new Progress(0, null, null, null), ct);

    internal Task<Pending?> Next(CancellationToken ct) => Transaction((db, token) =>
        db.Database.SqlQuery<Pending>($"""
          SELECT "OperationId" AS "Id",payload::text AS "Payload","CloudRevision" AS "Base","EntityVersion" AS "Version",
            "CreatedAtUtc" AS "At",dependency AS "Dependency","Attempts","RetryAtUtc" AS "Retry",issue AS "Issue"
          FROM public."Outbox" WHERE "State"<>4 AND issue IS DISTINCT FROM 'superseded' AND payload IS NOT NULL AND "EntityId"={scope.Branch}
            AND "OriginInstallationId"={scope.Installation} ORDER BY "EntityVersion" LIMIT 1
          """).SingleOrDefaultAsync(token), ct);

    internal Operation Upload(Pending entry)
    {
        var site = Decode<Site>(entry.Payload);
        return new(entry.Id, scope.Installation, scope.Branch, "branch", "update", 1, entry.Base, entry.Version,
            entry.At, entry.Dependency, site.Name, site.Address);
    }

    internal Task<bool> Finish(Pending entry, Reply result, CancellationToken ct) =>
        Transaction(async (db, token) =>
        {
            if (result.Scope != scope) throw new InvalidDataException();
            var outcome = result.Result == "duplicate" ? result.Prior : result.Result;
            if (outcome is not ("accepted" or "conflict" or "rejected" or "retry")) throw new InvalidDataException();
            var success = outcome == "accepted";
            if (success && result.Version != entry.Base + 1) throw new InvalidDataException();
            var state = success ? 4 : outcome == "retry" ? 1 : 3;
            var next = outcome == "retry" ? DateTimeOffset.UtcNow.AddSeconds(Delay(entry.Attempts)) : (DateTimeOffset?)null;
            var updated = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public."Outbox" SET "State"={state},"Attempts"="Attempts"+1,"RetryAtUtc"={next},
                    issue={(success ? null : outcome)},"AcknowledgedAtUtc"=CASE WHEN {success} THEN now() END,
                    history=history||jsonb_build_object('at',now(),'result',{outcome})
                WHERE "OperationId"={entry.Id} AND "Attempts"={entry.Attempts} AND "State"<>4
                """, token);
            if (updated != 1) return false;
            if (success) await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public."Checkpoints" SET base_version=greatest(base_version,{result.Version})
                WHERE "InstallationId"={scope.Installation}
                """, token);
            return true;
        }, ct);

    internal static int Delay(int attempts) => Random.Shared.Next(1, 1 + Math.Min(900, 5 << Math.Clamp(attempts, 0, 8)));

    internal Task<bool> Import(Progress before, Reply page, CancellationToken ct) => Transaction(async (db, token) =>
    {
        var (t, i, b, _) = scope;
        var snapshot = page.Result == "snapshot";
        if (page.Scope != scope || page.Result is not ("snapshot" or "page") || page.Cursor is not { Length: > 0 and < 2048 }
            || page.Revision < before.Revision || page.Changes is not { Length: <= 16 } changes ||
            snapshot && (changes.Length != 2 || changes.Count(x => x.Branch == b) != 1 || changes.Count(x => x.Branch == null) != 1))
            throw new InvalidDataException();
        var sql = db.Database;
        await sql.ExecuteSqlInterpolatedAsync($"SELECT set_config('gym.importing','yes',true)", token);
        await sql.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public."Checkpoints" ("TenantId","InstallationId","CloudRevision","UpdatedAtUtc")
            VALUES({t},{i},0,now()) ON CONFLICT DO NOTHING
            """, token);
        var locked = await sql.SqlQuery<Progress>($"""
            SELECT "CloudRevision" AS "Revision",cursor_token AS "Cursor",base_version AS "Base",command_id AS "Done"
            FROM public."Checkpoints" WHERE "InstallationId"={i} FOR UPDATE
            """).ToArrayAsync(token);
        var current = locked.Single();
        if (current != before) return false;
        var basis = current.Base;
        var last = before.Revision;
        foreach (var change in changes)
        {
            if (change.Branch != null && change.Branch != b || change.Revision > page.Revision ||
                (snapshot ? change.Revision != page.Revision : change.Revision <= last) ||
                change.Version <= 0 || change.Operation == Guid.Empty || change.At.Offset != TimeSpan.Zero)
                throw new InvalidDataException();
            last = change.Revision;
            var digest = Digest(change);
            var inserted = await sql.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public."Inbox" ("TenantId","OperationId","EntityId","Kind","OriginInstallationId",
                    "EntityVersion","CloudRevision","SchemaVersion","CreatedAtUtc","State","Attempts","AcknowledgedAtUtc",fingerprint)
                VALUES({t},{change.Operation},{change.Branch ?? t},{(change.Branch == null ? 1 : 2)},{i},
                    {change.Version},{change.Revision},1,{change.At},4,0,now(),{digest}) ON CONFLICT DO NOTHING
                """, token);
            if (inserted == 0)
            {
                if (!await sql.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT FROM public."Inbox" WHERE "OperationId"={change.Operation}
                      AND fingerprint={digest}) AS "Value"
                    """).SingleAsync(token)) throw new InvalidDataException();
                continue;
            }
            if (change.Branch == null)
            {
                var p = Decode<Profile>(change.Payload);
                var details = new GymDetails(p.Name, p.Email, p.Currency, p.Zone);
                if (p.Status is < 1 or > 3) throw new InvalidDataException();
                await sql.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public."Tenants" SET "Details_Name"={details.Name},"Details_ContactEmail"={details.ContactEmail},
                        "Details_Currency"={details.Currency},"Details_TimeZoneId"={details.TimeZoneId},
                        "Version"="Version"+1,"UpdatedAtUtc"=now() WHERE "Id"={t}
                    """, token);
                await sql.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public."Checkpoints" SET profile={Encode(p.Preferences)}::jsonb WHERE "InstallationId"={i}
                    """, token);
            }
            else
            {
                var site = Decode<Site>(change.Payload);
                if (!Text(site.Name, 150) || !Text(site.Address, 300) || site.Status is < 1 or > 3) throw new InvalidDataException();
                if (change.Version <= basis && !snapshot) continue;
                if (await sql.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public."Outbox" SET competing={Encode(change)}::jsonb WHERE "EntityId"={b}
                      AND "State"<>4 AND issue IS DISTINCT FROM 'superseded' AND payload IS NOT NULL
                    """, token) > 0) continue;
                if (change.Version < basis) throw new InvalidDataException();
                await sql.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public."Branches" SET "Name"={site.Name},"Address"={site.Address},"Status"={site.Status},
                      "Version"="Version"+1,"UpdatedAtUtc"=now() WHERE "TenantId"={t} AND "Id"={b}
                    """, token);
                basis = change.Version;
            }
        }
        await sql.ExecuteSqlInterpolatedAsync($"""
            UPDATE public."Checkpoints" SET cursor_token={page.Cursor},"CloudRevision"={page.Revision},
               "UpdatedAtUtc"=now(),base_version={basis},contact=now() WHERE "InstallationId"={i}
            """, token);
        return true;
    }, ct);
}
