using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text.Json;
using static Gymvoryn.Sync.Protocol;

namespace Gymvoryn.Sync;

internal sealed class CloudEngine(string connection, IDataProtectionProvider provider, TimeProvider clock)
{
    private readonly IDataProtector protector = provider.CreateProtector("Gymvoryn.Sync.Cursor.v1");
    private sealed record Receipt(string? Hash, string? Result, long? Version);
    private sealed record Command(string? Action, Guid? Target, Guid? Id);
    private string Cursor(Binding scope, long value) => protector.Protect(Encode(new Position(scope, value, clock.GetUtcNow().AddDays(7))));

    internal Task<Reply> Process(Snapshot verified, Transfer input, CancellationToken ct)
    {
        var scope = new Binding(verified.TenantId, verified.InstallationId, verified.BranchId, verified.Version);
        var (t, i, b, g) = scope;
        return Run(connection, scope, false, async (db, token) =>
        {
            var sql = db.Database;
            if(input.Action=="push"){
                var work=new IdentityWork(db,t,Guid.NewGuid(),token);
                try { await LicenseApi.Demand(work,t,"branches",clock.GetUtcNow()); }
                catch(AccessDenied){return new Reply(scope,"retry");}
                var decisions=await LicenseApi.Load(work,t);
                if(decisions.FirstOrDefault(x=>x.Installation==i)?.Action=="revoke")return new Reply(scope,"retry");
            }
            await sql.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({i.ToString()},6))", token);
            if (verified.ValidUntil <= clock.GetUtcNow() || !await sql.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT FROM public."Installations" WHERE "TenantId"={t} AND "Id"={i}
                    AND "BranchId"={b} AND "Status"=1 AND "Version"={g}) AS "Value"
                """).SingleAsync(token)) throw new AuthDenied();
            var site = await sql.SqlQuery<long>($"""
                SELECT b."Version" AS "Value" FROM public."Branches" b JOIN public."Tenants" t ON b."TenantId"=t."Id"
                WHERE b."Id"={b} AND t."Id"={t} AND b."Status"=1 AND t."Status"=1 FOR UPDATE OF b FOR SHARE OF t
                """).ToArrayAsync(token);
            if (site.Length != 1) throw new AuthDenied();
            if (input.Action == "devices" && input.Devices != null)
                return await DeviceExchange.Cloud(db, scope, input.Devices, clock.GetUtcNow(), token);
            if (input.Action == "push") return await Push(db, scope, input.Operation, site[0], token);
            if (input.Operation != null) return new Reply(scope, "rejected");
            var head = await sql.SqlQuery<long>($"""
                SELECT coalesce((SELECT revision FROM public.sync_heads WHERE tenant={t}),0) AS "Value"
                """).SingleAsync(token);
            if (input.Action == "bootstrap")
            {
                var items = await sql.SqlQuery<Change>($"""
                    SELECT {head} AS "Revision",gen_random_uuid() AS "Operation",NULL::uuid AS "Branch",
                      "Version",jsonb_build_object('name',"Details_Name",'email',"Details_ContactEmail",
                      'currency',"Details_Currency",'zone',"Details_TimeZoneId",'preferences',preferences,'status',1)::text AS "Payload",
                      now() AS "At" FROM public."Tenants" WHERE "Id"={t}
                    UNION ALL
                    SELECT {head},gen_random_uuid(),"Id","Version",jsonb_build_object('name',"Name",'address',"Address",'status',1)::text,now()
                      FROM public."Branches" WHERE "TenantId"={t} AND "Id"={b}
                    """).ToArrayAsync(token);
                return new Reply(scope, "snapshot", Cursor: Cursor(scope, head), Revision: head, Changes: items);
            }
            if (input.Action == "status") return new Reply(scope, "status", Revision: head);
            if (input.Cursor is not { Length: > 0 and < 2048 }) return new Reply(scope, "bootstrap-required");
            Position pos;
            try { pos = Decode<Position>(protector.Unprotect(input.Cursor)); }
            catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException)
            {
                return new Reply(scope, "bootstrap-required");
            }
            if (pos.Scope != scope || pos.Expires <= clock.GetUtcNow() || pos.Revision > head)
                return new Reply(scope, "bootstrap-required");
            if (input.Action == "pull")
            {
                var rows = await sql.SqlQuery<Change>($"""
                    SELECT revision AS "Revision",operation AS "Operation",branch AS "Branch",entity_version AS "Version",
                        payload::text AS "Payload",event_time AS "At" FROM public.sync_feed
                    WHERE tenant={t} AND (branch IS NULL OR branch={b}) AND revision>{pos.Revision} AND revision<={head}
                    ORDER BY revision LIMIT 17
                    """).ToArrayAsync(token);
                var more = rows.Length > 16;
                var through = more ? rows[15].Revision : head;
                return new Reply(scope, "page", Cursor: Cursor(scope, through), Revision: through, Changes: rows.Take(16).ToArray(), More: more);
            }
            if (input.Action != "ack" || input.Pending < 0 || input.Failed < 0 || input.Conflicts < 0 ||
               input.Error is not (null or "network" or "conflict" or "rejected" or "retry")) return new Reply(scope, "rejected");
            if (input.Review is { } review && (input.Conflicts == 0 || review.Operation == Guid.Empty ||
                review.Last == Guid.Empty || review.Version <= 0 || review.Local == null || review.Cloud == null ||
                !Text(review.Local.Name, 150) || !Text(review.Local.Address, 300) ||
                !Text(review.Cloud.Name, 150) || !Text(review.Cloud.Address, 300))) return new Reply(scope, "rejected");
            var metadata = input.Review == null ? null : Encode(input.Review);
            var complete = pos.Revision == head && input.Pending == 0 && input.Failed == 0 && input.Conflicts == 0;
            await sql.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public."Checkpoints" ("TenantId","InstallationId","CloudRevision","UpdatedAtUtc",contact,completed,pending,failures,conflicts,issue,review)
                VALUES ({t},{i},{pos.Revision},now(),now(),CASE WHEN {complete} THEN now() END,
                    {input.Pending},{input.Failed},{input.Conflicts},{input.Error},{metadata}::jsonb)
                ON CONFLICT ("TenantId","InstallationId") DO UPDATE SET "CloudRevision"=excluded."CloudRevision",
                    "UpdatedAtUtc"=now(),contact=now(),completed=coalesce(excluded.completed,"Checkpoints".completed),
                    pending=excluded.pending,failures=excluded.failures,conflicts=excluded.conflicts,issue=excluded.issue,
                    review=excluded.review,
                    errors=CASE WHEN excluded.issue IS NOT NULL AND excluded.issue IS DISTINCT FROM "Checkpoints".issue
                      THEN (jsonb_build_array(jsonb_build_object('at',now(),'code',excluded.issue))||"Checkpoints".errors)-10
                      ELSE "Checkpoints".errors END,
                    command=CASE WHEN "Checkpoints".command_id={input.CommandId} THEN NULL ELSE "Checkpoints".command END
                WHERE "Checkpoints"."CloudRevision"<=excluded."CloudRevision"
                """, token);
            var cmd = await sql.SqlQuery<Command>($"""
                SELECT command AS "Action",target AS "Target",command_id AS "Id" FROM public."Checkpoints"
                WHERE "TenantId"={t} AND "InstallationId"={i}
                """).SingleAsync(token);
            return new Reply(scope, complete ? "complete" : "acknowledged", Revision: head, Command: cmd.Action, Target: cmd.Target, CommandId: cmd.Id);
        }, ct);
    }

    private static async Task<Reply> Push(GymContext db, Binding scope, Operation? op, long current, CancellationToken ct)
    {
        if (op == null || !Valid(op, scope)) return new(scope, "rejected");
        var (t, i, b, _) = scope;
        var sql = db.Database;
        var hash = Digest(op);
        var receipt = await sql.SqlQuery<Receipt>($"""
            SELECT fingerprint AS "Hash",outcome AS "Result","CloudRevision" AS "Version"
            FROM public."Inbox" WHERE "TenantId"={t} AND "OperationId"={op.Id}
            """).SingleOrDefaultAsync(ct);
        if (receipt != null) return receipt.Hash == hash ? new(scope, "duplicate", receipt.Version ?? 0, Prior: receipt.Result) : new(scope, "rejected");
        if (op.Dependency.HasValue && !await sql.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT FROM public."Inbox" WHERE "TenantId"={t} AND "OperationId"={op.Dependency}
              AND "OriginInstallationId"={i} AND "EntityId"={b} AND outcome='accepted' AND "CloudRevision"={op.Base}) AS "Value"
            """).SingleAsync(ct)) return new(scope, "rejected");
        var result = "conflict";
        if (current == op.Base)
        {
            await sql.ExecuteSqlInterpolatedAsync($"SELECT set_config('gym.operation',{op.Id.ToString()},true)", ct);
            if (await sql.ExecuteSqlInterpolatedAsync($"""
                UPDATE public."Branches" SET "Name"={op.Name},"Address"={op.Address},"Version"="Version"+1,"UpdatedAtUtc"=now()
                WHERE "TenantId"={t} AND "Id"={b} AND "Version"={current}
                """, ct) != 1) throw new DbUpdateConcurrencyException();
            result = "accepted";
            current++;
        }
        await sql.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public."Inbox" ("TenantId","OriginInstallationId","EntityId","Kind","OperationId","EntityVersion",
              "CloudRevision","SchemaVersion","CreatedAtUtc","Attempts","State","AcknowledgedAtUtc",fingerprint,outcome)
            VALUES ({t},{i},{b},2,{op.Id},{op.Version},{current},1,{op.At},0,4,now(),{hash},{result})
            """, ct);
        db.Audit.Add(new AuditEvent
        {
            TenantId = t,
            ActorId = i,
            CorrelationId = op.Id,
            EntityId = b,
            Kind = ResourceKind.Branch,
            Action = AuditAction.Updated,
            Outcome = result == "accepted" ? AuditOutcome.Allowed : AuditOutcome.Denied
        });
        await ((Gymvoryn.Application.Interfaces.IUnitOfWork)db).SaveChangesAsync(ct);
        return new(scope, result, current);
    }
}
