using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Gymvoryn.Sync;

internal sealed record Control(string Action, string? Fingerprint = null);
internal sealed record Report(Guid Id, string Name, string Branch, int Status, long? Revision,
    DateTimeOffset? Contact, DateTimeOffset? Completed, int? Pending, int? Failures, int? Conflicts,
    string? Issue, string? Errors, string? Requested, string? AppVersion, DateTimeOffset? ValidUntil,
    DateTimeOffset? Heartbeat, long? Downloads, string? Details);

internal static class Monitoring
{
    internal static void MapReports(this WebApplication app)
    {
        app.MapGet("/api/v1/platform/tenants/{tenant:guid}/sync",
            (Guid tenant, RequestIdentity identity, IdentityStore store, CancellationToken ct) =>
            store.Run(Guid.Empty, identity.OperationId, async w =>
            {
                if (tenant == Guid.Empty || identity.Principal?.TenantId != null) throw new AccessDenied();
                var db = w.Db.Database;
                await db.ExecuteSqlInterpolatedAsync($"SELECT set_config('gym.tenant_id',{tenant.ToString()},true)", ct);
                return await db.SqlQuery<Report>($"""
                    SELECT i."Id",i."Name",b."Name" AS "Branch",i."Status",c."CloudRevision" AS "Revision",
                    c.contact AS "Contact",c.completed AS "Completed",c.pending AS "Pending",
                    c.failures AS "Failures",c.conflicts AS "Conflicts",c.issue AS "Issue",c.errors::text AS "Errors",
                    split_part(c.command,':',1) AS "Requested",k.app_version AS "AppVersion",
                    k.valid_until AS "ValidUntil",k.last_seen AS "Heartbeat",NULL::bigint AS "Downloads",NULL::text AS "Details"
                    FROM public."Installations" i JOIN public."Branches" b ON b."TenantId"=i."TenantId" AND b."Id"=i."BranchId"
                    LEFT JOIN public.installation_keys k ON k.tenant=i."TenantId" AND k.installation=i."Id"
                    LEFT JOIN public."Checkpoints" c ON c."TenantId"=i."TenantId" AND c."InstallationId"=i."Id"
                    WHERE i."TenantId"={tenant} ORDER BY i."Name"
                    """).ToArrayAsync(ct);
            }, ct)).WithMetadata(new Realm(true)).RequireAuthorization("installations.view");

        app.MapGet("/api/v1/gym/sync", (RequestIdentity identity, IdentityStore store, CancellationToken ct) =>
            store.Run(Owner(identity), identity.OperationId, async w =>
            {
                var rows = await w.Db.Database.SqlQuery<Report>($"""
                    SELECT i."Id",i."Name",b."Name" AS "Branch",i."Status",c."CloudRevision" AS "Revision",
                    c.contact AS "Contact",c.completed AS "Completed",c.pending AS "Pending",c.failures AS "Failures",
                    c.conflicts AS "Conflicts",c.issue AS "Issue",c.errors::text AS "Errors",
                    split_part(c.command,':',1) AS "Requested",NULL::text AS "AppVersion",
                    NULL::timestamptz AS "ValidUntil",c.contact AS "Heartbeat",
                    CASE WHEN c.contact IS NOT NULL THEN (SELECT count(*) FROM public.sync_feed f
                        WHERE f.tenant=i."TenantId" AND (f.branch IS NULL OR f.branch=i."BranchId")
                        AND f.revision>c."CloudRevision") END AS "Downloads",c.review::text AS "Details"
                    FROM public."Installations" i JOIN public."Branches" b ON b."TenantId"=i."TenantId" AND b."Id"=i."BranchId"
                    LEFT JOIN public."Checkpoints" c ON c."TenantId"=i."TenantId" AND c."InstallationId"=i."Id"
                    WHERE i."TenantId"={w.Scope} ORDER BY i."Name"
                    """).ToArrayAsync(ct);
                return rows.Select(row => new
                {
                    row.Id,
                    row.Name,
                    row.Branch,
                    row.Status,
                    row.Revision,
                    row.Contact,
                    row.Completed,
                    row.Pending,
                    row.Failures,
                    row.Conflicts,
                    row.Issue,
                    row.Errors,
                    row.Requested,
                    row.Heartbeat,
                    row.Downloads,
                    row.Details,
                    Fingerprint = row.Details == null ? null : Protocol.Digest(Protocol.Decode<Review>(row.Details))
                }).ToArray();
            }, ct)).WithMetadata(new Realm(false)).RequireAuthorization("sync.view");

        app.MapPost("/api/v1/gym/sync/{id:guid}", (Guid id, Control input, RequestIdentity identity, IdentityStore store, CancellationToken ct) =>
            store.Run(Owner(identity), identity.OperationId, async w =>
            {
                var action = input.Action;
                Guid? target = null;
                var sql = w.Db.Database;
                if (action is "cloud" or "local")
                {
                    var json = await sql.SqlQuery<string>($"""
                        SELECT review::text AS "Value" FROM public."Checkpoints"
                        WHERE "InstallationId"={id} AND review IS NOT NULL FOR UPDATE
                        """).ToArrayAsync(ct);
                    if (json.Length != 1) throw new DbUpdateConcurrencyException();
                    var review = Protocol.Decode<Review>(json[0]);
                    if (input.Fingerprint != Protocol.Digest(review)) throw new DbUpdateConcurrencyException();
                    target = review.Operation;
                    action += ":" + input.Fingerprint;
                }
                else if (action is not ("run" or "retry" or "bootstrap")) throw new InvalidInput();
                if (await sql.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO public."Checkpoints" ("TenantId","InstallationId","CloudRevision","UpdatedAtUtc",command,command_id,target)
                    SELECT "TenantId","Id",0,now(),{action},{identity.OperationId},{target}
                    FROM public."Installations" WHERE "Id"={id} AND "TenantId"={w.Scope} AND "Status"=1
                    ON CONFLICT ("TenantId","InstallationId") DO UPDATE SET command=excluded.command,
                      command_id=excluded.command_id,target=excluded.target WHERE "Checkpoints".command IS NULL
                    """, ct) != 1) throw new DbUpdateConcurrencyException();
                w.Actor = identity.ActorId;
                w.Record("sync." + input.Action, id);
                return Results.Accepted();
            }, ct)).WithMetadata(new Realm(false)).RequireAuthorization("sync.configure");
    }

    private static Guid Owner(RequestIdentity current) => current.Principal is { Role: "GymOwner", TenantId: Guid id }
        ? id : throw new AccessDenied();
}
