using Gymvoryn.Licensing;
using Gymvoryn.Infrastructure.Persistence;
using Gymvoryn.Domain.Members;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record MemberEnrollment(Guid Installation, Guid User, int Minutes, bool Reserve, bool Revoke = false, bool FinanceReplica = false);
internal sealed record MemberRequest(Guid LeaseId, long Position, Guid? User = null, Guid? Stamp = null, MemberEdit? Edit = null, long TermPosition = 0, TermCommand? Command = null, long FeePosition = 0);
internal sealed record MemberPage(LicenseScope Scope, SignedStaffGrant Grant, long Position, Guid[] Slots, Member[] Members, string Result, Member? Conflict, TermRow[]? Terms = null, string? Decision = null, FeeRow[]? Finance = null);
internal sealed record MemberRevision(long Revision, Guid Id);
internal static partial class MemberApi
{
    internal static void MapMemberTransfer(this WebApplication app)
    {
        app.MapPost("/api/v1/gym/members/offline", (MemberEnrollment enrollment, IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
        Run(store, user, clock, !enrollment.Revoke, async (w, p, branches) =>
        {
            if (p.Role != "GymOwner" || enrollment.Minutes is < 1 or > 480) throw new AccessDenied();
            var db = w.Db.Database;
            var id = enrollment.Installation;
            var branch = await db.SqlQuery<Guid>($"""
 SELECT "BranchId" AS "Value" FROM public."Installations" WHERE "Id"={id} AND "TenantId"={w.Scope}
 """).SingleOrDefaultAsync(ct);
            if (!branches.Contains(branch)) throw new AccessDenied();
            if (!enrollment.Revoke)
            {
                await Staff(w, enrollment.User, branch, clock.GetUtcNow());
                if (enrollment.Reserve)
                {
                    await Capacity(w, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
                    await db.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.member_slots(tenant,id,branch,installation) VALUES({w.Scope},{Guid.NewGuid()},{branch},{id})
 """, ct);
                }
            }
            await db.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.member_devices(tenant,installation,branch,state) VALUES({w.Scope},{id},{branch},{JsonSerializer.Serialize(enrollment, Json)}::jsonb)
 ON CONFLICT(tenant,installation) DO UPDATE SET state=excluded.state
 """, ct);
            w.Record(enrollment.Revoke ? "member.offline.revoked" : "member.offline.enabled", id);
            return new { branch };
        }, ct)).WithMetadata(new Realm(false)).RequireAuthorization("users.update");
        app.MapPost("/api/v1/installation/members", (HttpContext http, MemberRequest request, IdentityStore store, ILicenseKey key, TimeProvider clock, CancellationToken ct) =>
        {
            var machine = (Snapshot)http.Items[typeof(Snapshot)]!;
            return store.Run(machine.TenantId, Guid.NewGuid(), w => Transfer(w, machine, request, key, clock), ct);
        }).RequireAuthorization("installation.members").RequireRateLimiting("credentials");
    }
    private static async Task<Account> Staff(IdentityWork w, Guid user, Guid branch, DateTimeOffset now)
    {
        var account = await w.Accounts.SingleOrDefaultAsync(x => x.Id == user, w.Ct) ?? throw new AccessDenied();
        if (!account.Active || account.LockedUntil > now || account.Role is not ("Manager" or "Receptionist") ||
        !await w.Db.Set<BranchGrant>().AnyAsync(x => x.ScopeId == w.Scope && x.UserId == user && x.BranchId == branch && x.Enabled, w.Ct)) throw new AccessDenied();
        return account;
    }
    private static async Task<MemberPage> Transfer(IdentityWork w, Snapshot machine, MemberRequest req, ILicenseKey signer, TimeProvider clock)
    {
        var t = w.Scope; var i = machine.InstallationId; var b = machine.BranchId; var db = w.Db.Database;
        var events = await LicenseApi.Load(w, t);
        await db.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({i.ToString()},6))", w.Ct);
        var now = clock.GetUtcNow();
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        if (req.Position < 0 || machine.ValidUntil <= now || !await w.ActiveTenant() || !(await w.Branches()).Contains(b) ||
        !await db.SqlQuery<bool>($"""
 SELECT EXISTS(SELECT FROM public."Installations" WHERE "TenantId"={t} AND "Id"={i} AND "BranchId"={b}
 AND "Version"={machine.Version} AND "Status"=1) AS "Value"
 """).SingleAsync(w.Ct)) throw new AccessDenied();
        var last = events.FirstOrDefault(x => x.Installation == i);
        var grant = (await CommercialApi.Read(w, t, day)).Single().Entitlement;
        if (last?.Action != "issue" || grant?.Plan.Features.Contains("members") != true || LicenseApi.Policy(events)?.Features.Contains("members") != true)
            throw new AccessDenied();
        var lease = JsonSerializer.Deserialize<Lease>(last.Data, Json)!;
        var scope = new LicenseScope(t, i, b, machine.Version, CommercialSignature.Thumbprint(machine.PublicKey));
        if (lease.Scope != scope || lease.Id != req.LeaseId || lease.Subscription != grant.Subscription || !lease.Allows("members", now)) throw new AccessDenied();
        var state = await db.SqlQuery<string>($"""
 SELECT state::text AS "Value" FROM public.member_devices WHERE installation={i} AND branch={b}
 """).SingleOrDefaultAsync(w.Ct) ?? throw new AccessDenied();
        var approval = JsonSerializer.Deserialize<MemberEnrollment>(state, Json)!;
        if (approval.Revoke) throw new AccessDenied();
        var user = await Staff(w, approval.User, b, now);
        w.Actor = user.Id;
        using var key = signer.Open() ?? throw new AccessDenied();
        var proof = SignedStaffGrant.Create(lease, user.Id, user.Stamp, user.Role, now, approval.Minutes, key);
        var result = "page";
        Member? conflict = null;
        if (req.Edit is { } edit)
        {
            if (req.User != user.Id || req.Stamp != user.Stamp || edit.Branch != b ||
            edit.Action is not ("create" or "edit" or "status") || edit.Status == MemberStatus.Archived ||
            user.Role != "Manager" && edit.Action != "create") throw new AccessDenied();
            var consumed = false;
            if (edit.Action == "create")
            {
                var slot = await db.SqlQuery<bool>($"""
 SELECT spent AS "Value" FROM public.member_slots WHERE id={edit.Id} AND installation={i} AND branch={b}
 """).SingleAsync(w.Ct);
                consumed = slot;
                if (!slot && await db.SqlQueryRaw<long>("""SELECT count(*) AS "Value" FROM public.members""").SingleAsync(w.Ct) >= grant.Plan.Members) throw new AccessDenied();
            }
            try
            {
                await Apply(w, edit, [b], day, true);
                if (edit.Action == "create" && !consumed) await db.ExecuteSqlInterpolatedAsync($"UPDATE public.member_slots SET spent=true WHERE id={edit.Id}", w.Ct);
                result = "accepted";
            }
            catch (DbUpdateConcurrencyException)
            {
                conflict = (await Rows(w).SingleOrDefaultAsync(x => x.Id == edit.Id && x.Branch == b, w.Ct))?.Decode();
                result = "conflict";
            }
        }
        var revisions = await db.SqlQuery<MemberRevision>($"""
 SELECT revision AS "Revision",member AS "Id" FROM public.member_events WHERE branch={b} AND revision>{req.Position} ORDER BY revision LIMIT 16
 """).ToArrayAsync(w.Ct);
        var ids = revisions.Select(x => x.Id).Distinct().ToArray();
        var rows = await Rows(w).Where(x => x.Branch == b && ids.Contains(x.Id)).ToArrayAsync(w.Ct);
        var slots = await db.SqlQuery<Guid>($"""
 SELECT id AS "Value" FROM public.member_slots WHERE installation={i} AND branch={b} AND NOT spent ORDER BY id LIMIT 32
 """).ToArrayAsync(w.Ct);
        TermRow[]? terms = null;
        string? decision = null;
        var permissions = Gymvoryn.Application.Security.AccessRules.Grants(user.Role);
        if (permissions.Contains("memberships.view") && lease.Allows("memberships", now) && grant.Plan.Features.Contains("memberships") && LicenseApi.Policy(events)?.Features.Contains("memberships") == true)
        {
            if (req.TermPosition < 0) throw new InvalidInput();
            await db.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({t.ToString()},812))", w.Ct);
            if (req.Command is { } command)
            {
                if (req.Edit != null || req.User != user.Id || req.Stamp != user.Stamp || command.Branch != b || command.Member == null ||
                command.Action is not ("assign" or "renew" or "freeze" or "resume") || command.Discount != 0 ||
                !permissions.Contains(command.Action == "assign" ? "memberships.create" : "memberships.update")) throw new AccessDenied();
                try { await ExecuteTerm(w, command, now, false); decision = "accepted"; }
                catch (Exception ex) when (ex is DbUpdateConcurrencyException or InvalidInput or Gymvoryn.Domain.Common.BusinessRuleException) { decision = "conflict"; }
            }
            terms = await Events(w, b, req.TermPosition).Take(16).ToArrayAsync(w.Ct);
        }
        else if (req.Command != null) throw new AccessDenied();
        FeeRow[]? finance = null;
        if (approval.FinanceReplica && terms != null && lease.Allows("finance", now) && grant.Plan.Features.Contains("finance") && LicenseApi.Policy(events)?.Features.Contains("finance") == true)
        {
            if (req.FeePosition < 0) throw new InvalidInput();
            await LockFees(w);
            finance = await Fees(w, b, req.FeePosition).Take(8).ToArrayAsync(w.Ct);
        }
        w.Record("member.exchange", i);
        return new(scope, proof, revisions.LastOrDefault()?.Revision ?? req.Position, slots, rows.Select(x => x.Decode()).ToArray(), result, conflict, terms, decision, finance);
    }
}
