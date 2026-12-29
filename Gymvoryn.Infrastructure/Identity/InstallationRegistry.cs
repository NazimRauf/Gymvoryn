using Gymvoryn.Domain.Organizations;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record Machine(Guid Id, Guid TenantId, Guid BranchId, string Name, InstallationStatus Status,
    long Version, DateTimeOffset CreatedAtUtc, DateTimeOffset? Activated, DateTimeOffset? LastSeen,
    DateTimeOffset? ValidUntil, DateTimeOffset? Deadline, string? AppVersion, string? PublicKey, Guid? Predecessor);
internal sealed record NewMachine(Guid BranchId, string Name);
internal sealed record MachineAction(string Action, long Version);
internal sealed record Handoff(Guid Id, string? Code, DateTimeOffset? Expires);

internal sealed partial class IdentityService
{
    internal static IQueryable<Machine> Machines(IdentityWork w, Guid tenant) =>
        w.Db.Database.SqlQuery<Machine>($"""
            SELECT i."Id",i."TenantId",i."BranchId",i."Name",i."Status",i."Version",i."CreatedAtUtc",
              k.activated AS "Activated",k.last_seen AS "LastSeen",k.valid_until AS "ValidUntil",
              k.deadline AS "Deadline",k.app_version AS "AppVersion",k.public_key AS "PublicKey",
              k.predecessor AS "Predecessor"
            FROM public."Installations" i LEFT JOIN public.installation_keys k
              ON k.tenant=i."TenantId" AND k.installation=i."Id" WHERE i."TenantId"={tenant}
            """);

    internal Task<object> DirectoryMachines(Guid tenant, Guid? id, CancellationToken ct) =>
        WithSession<object>(async (w, actor, _) =>
        {
            await TargetGym(w, tenant);
            if (!w.Platform) throw new AccessDenied();
            var rows = Machines(w, tenant);
            if (id == null) return await rows.OrderByDescending(x => x.CreatedAtUtc).ToArrayAsync(ct);
            var machine = await rows.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new MissingGym();
            var history = await w.Db.Set<SecurityEvent>().Where(x => x.ScopeId == w.Scope && x.Subject == id &&
                x.Action.StartsWith("installation.")).OrderByDescending(x => x.AtUtc).Take(50)
                .Select(x => new { x.AtUtc, x.Action }).ToArrayAsync(ct);
            return new { machine, history };
        }, ct);

    private static async Task RequireLiveSite(IdentityWork w, Guid tenant, Guid branch)
    {
        var rows = await w.Db.Database.SqlQuery<Guid>($"""
            SELECT b."Id" AS "Value" FROM public."Branches" b JOIN public."Tenants" t ON t."Id"=b."TenantId"
            WHERE b."TenantId"={tenant} AND b."Id"={branch} AND b."Status"=1 AND t."Status"=1 FOR SHARE OF b,t
            """).ToArrayAsync(w.Ct);
        if (rows.Length != 1) throw new InstallationError("inactive-site");
    }

    internal Task<Handoff> ManageMachine(Guid tenant, NewMachine? input, Guid? existing, MachineAction? change,
        IConfiguration config, CancellationToken ct) => WithSession(async (w, actor, _) =>
    {
        if (!w.Platform || actor.Role != "SuperAdmin") throw new AccessDenied();
        await TargetGym(w, tenant);
        var db = w.Db.Database;
        var id = Guid.NewGuid();
        if (existing is Guid old && change != null)
        {
            await db.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({old.ToString()},6))",ct);
            var current = await Machines(w, tenant).SingleOrDefaultAsync(x => x.Id == old, ct) ?? throw new MissingGym();
            if (change.Action == "activate") throw new AccessDenied();
            var next = Installation.Next(current.Status, change.Action);
            if (change.Action is "resume" or "replace" or "rotate")
                await RequireLiveSite(w, tenant, current.BranchId);
            Check(await db.ExecuteSqlInterpolatedAsync($"""
                UPDATE public."Installations" SET "Status"={(int)next},"Version"="Version"+1,"UpdatedAtUtc"=now()
                WHERE "Id"={old} AND "TenantId"={tenant} AND "Version"={change.Version} AND "Status"={(int)current.Status}
                """, ct));
            w.Record("installation." + change.Action, old);
            if (change.Action is "revoke" or "replace")
                await db.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public.installation_keys SET invitation=NULL,deadline=NULL,valid_until=NULL
                    WHERE installation={old} AND tenant={tenant}
                    """, ct);
            if (change.Action == "replace") input = new(current.BranchId, current.Name);
            else if (change.Action == "rotate") id = old;
            else return new Handoff(old, null, null);
        }
        if (input != null)
        {
            await RequireLiveSite(w, tenant, input.BranchId);
            if (existing == null) await CommercialApi.RequireCapacity(w, tenant, true, Now);
            var name = Credentials.Text(input.Name);
            await db.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public."Installations" ("Id","TenantId","BranchId","Name","Status","Version","CreatedAtUtc")
                VALUES ({id},{tenant},{input.BranchId},{name},4,1,{Now})
                """, ct);
            w.Record("installation.registered", id);
        }
        var raw = Credentials.Random();
        var minutes = Math.Clamp(config.GetValue("Activation:Minutes", 10), 1, 30);
        var expires = Now.AddMinutes(minutes);
        var predecessor = change?.Action == "replace" ? existing : null;
        await db.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.installation_keys (tenant,installation,invitation,deadline,predecessor)
            VALUES ({tenant},{id},{Credentials.Digest(raw)},{expires},{predecessor})
            ON CONFLICT (tenant,installation) DO UPDATE SET invitation=excluded.invitation,
              deadline=excluded.deadline,valid_until=NULL
            """, ct);
        w.Record("installation.invited", id);
        return new Handoff(id, $"{tenant:N}.{id:N}.{raw}", expires);
    }, ct);
}
