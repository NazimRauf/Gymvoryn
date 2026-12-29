using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Domain.Members;
using Gymvoryn.Licensing;
using Microsoft.EntityFrameworkCore;
using static Gymvoryn.Sync.Protocol;
namespace Gymvoryn.Sync;

// A trusted enrollment host must supply the bound installation and protected lease store.
internal sealed class OfflineStaffVerifier(string connection, OfflineLicenses licenses, LicenseScope scope,
    TimeProvider clock) : IOfflineStaffVerifier
{
    public async Task<StaffGrant?> Current(CancellationToken ct)
    {
        try
        {
            var lease = await licenses.Check(connection, scope, ct);
            if (lease == null) return null;
            var pins = licenses.Pins();
            var replica = await new MemberReplica(connection, lease, pins, clock).Read(ct);
            return replica.Grant?.Verify(lease, pins, clock.GetUtcNow());
        }
        catch (LicenseDenied) { return null; }
    }
}

// Only trusted host code can supply a verified lease. No anonymous local member routes.
internal sealed class MemberReplica(string connection, Lease lease, IReadOnlyDictionary<string, string> pins, TimeProvider clock)
{
    internal sealed record Pending(Guid User, Guid Stamp, MemberEdit Edit, Member? Conflict = null);
    internal sealed record Replica(long Position, SignedStaffGrant? Grant, Pending[] Outbox, long TermPosition = 0, QueuedTerm? Term = null, long FeePosition = 0);
    internal sealed record QueuedTerm(Guid User, Guid Stamp, TermCommand Command, bool Conflict = false);
    internal Task<bool> QueueTerm(Guid actor, TermCommand command, CancellationToken ct) => Work<bool>((_, s) =>
    {
        var now = clock.GetUtcNow();
        var grant = s.Grant?.Verify(lease, pins, now) ?? throw new LicenseDenied();
        if (!lease.Allows("memberships", now) || grant.User != actor || s.Term != null || command.Branch != scope.Branch || command.Discount != 0 ||
        command.Member == null || command.Action is not ("assign" or "renew" or "freeze" or "resume") ||
        !grant.Permissions.Contains(command.Action == "assign" ? "memberships.create" : "memberships.update")) throw new LicenseDenied();
        return Task.FromResult((s with { Term = new(actor, grant.Stamp, command) }, true));
    }, ct);
    internal Task<bool> AcceptTermConflict(Guid actor, Guid reviewed, CancellationToken ct) => Work<bool>((_, s) =>
    {
        var grant = s.Grant?.Verify(lease, pins, clock.GetUtcNow()) ?? throw new LicenseDenied();
        if (grant.Role != "Manager" || grant.User != actor || s.Term is not { Conflict: true } q || q.Command.Operation != reviewed) throw new LicenseDenied();
        return Task.FromResult((s with { Term = null }, true));
    }, ct);
    private readonly LicenseScope scope = lease.Scope;
    private async Task<T> Work<T>(Func<IdentityWork, Replica, Task<(Replica State, T Value)>> body, CancellationToken ct)
    {
        var (t, i, b, g, _) = scope;
        return await Run(connection, new Binding(t, i, b, g), true, async (db, token) =>
        {
            var sql = db.Database;
            await sql.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({i.ToString()},81))", token);
            var content = await sql.SqlQuery<string>($"""
 SELECT state::text AS "Value" FROM public.member_devices WHERE installation={i} AND branch={b}
 """).SingleOrDefaultAsync(token);
            var state = content == null ? new Replica(0, null, []) : Decode<Replica>(content);
            var (updated, result) = await body(new IdentityWork(db, t, Guid.NewGuid(), token), state);
            if (updated != state) await sql.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.member_devices(tenant,installation,branch,position,state)
 VALUES({t},{i},{b},{updated.Position},{Encode(updated)}::jsonb)
 ON CONFLICT(tenant,installation) DO UPDATE SET state=excluded.state,position=excluded.position
 """, token);
            return result;
        }, ct);
    }
    internal Task<Replica> Read(CancellationToken ct) => Work<Replica>((_, s) => Task.FromResult((s, s)), ct);
    internal Task<Member> Queue(Guid authenticated, MemberEdit edit, CancellationToken ct) => Work<Member>(async (w, s) =>
    {
        var now = clock.GetUtcNow();
        var grant = s.Grant?.Verify(lease, pins, now) ?? throw new LicenseDenied();
        if (authenticated != grant.User || edit.Branch != scope.Branch || edit.Action is not ("create" or "edit" or "status") ||
        edit.Status == MemberStatus.Archived || !grant.Permissions.Contains(edit.Action == "create" ? "members.create" : "members.update") ||
        s.Outbox.Any(x => x.Edit.Id == edit.Id)) throw new LicenseDenied();
        if (edit.Action == "create" && await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
 UPDATE public.member_slots SET spent=true WHERE id={edit.Id} AND installation={scope.Installation} AND NOT spent
 """, ct) != 1) throw new LicenseDenied();
        w.Actor = authenticated;
        var m = await MemberApi.Apply(w, edit, [scope.Branch], DateOnly.FromDateTime(now.UtcDateTime), true, true);
        return (s with { Outbox = [.. s.Outbox, new(authenticated, grant.Stamp, edit)] }, m);
    }, ct);
    private async Task Store(IdentityWork w, Member m, bool force = false)
    {
        if (m.Tenant != scope.Tenant || m.Branch != scope.Branch) throw new LicenseDenied();
        m.Validate(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.members(tenant,id,branch,number,registered,status,version,profile,phone)
 VALUES({m.Tenant},{m.Id},{m.Branch},{m.Number},{m.Registered},{(int)m.Status},{m.Version},{Encode(m.Profile)}::jsonb,{MemberProfile.Digits(m.Profile.Contact.Phone)})
 ON CONFLICT(tenant,id) DO UPDATE SET profile=excluded.profile,phone=excluded.phone,version=excluded.version,status=excluded.status,updated=now()
 WHERE members.branch=excluded.branch AND ({force} OR members.version<excluded.version)
 """, w.Ct);
    }
    internal Task<bool> AcceptCloud(Guid user, Guid operation, long reviewedVersion, CancellationToken ct) => Work<bool>(async (w, s) =>
    {
        var grant = s.Grant?.Verify(lease, pins, clock.GetUtcNow()) ?? throw new LicenseDenied();
        var pending = s.Outbox.Single(x => x.Edit.Operation == operation);
        if (grant.User != user || grant.Role != "Manager" || pending.Conflict is not { } conflict || conflict.Version != reviewedVersion) throw new LicenseDenied();
        await Store(w, conflict, true);
        await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.member_events(tenant,operation,member,branch,actor,action,status,version,digest)
 VALUES({scope.Tenant},{Guid.NewGuid()},{conflict.Id},{scope.Branch},{user},'accept-cloud',{(int)conflict.Status},{conflict.Version},{Digest(pending)})
 """, ct);
        return (s with { Outbox = s.Outbox.Where(x => x != pending).ToArray() }, true);
    }, ct);
    internal async Task Tick(Func<MemberRequest, CancellationToken, Task<MemberPage>> exchange, CancellationToken ct)
    {
        var before = await Read(ct);
        var pending = before.Outbox.FirstOrDefault(x => x.Conflict == null);
        var send = pending == null && before.Term is { Conflict: false } ? before.Term : null;
        var request = new MemberRequest(lease.Id, before.Position, pending?.User ?? send?.User, pending?.Stamp ?? send?.Stamp, pending?.Edit, before.TermPosition, send?.Command, before.FeePosition);
        MemberPage page;
        try { page = await exchange(request, ct); }
        catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized)
        {
            await Work<bool>((_, s) => Task.FromResult((s with { Grant = null }, false)), ct);
            throw;
        }
        if (page.Scope != scope || page.Position < before.Position || page.Members.Length > 16 || page.Slots.Length > 32) throw new LicenseDenied();
        var grant = page.Grant.Verify(lease, pins, clock.GetUtcNow());
        await Work<bool>(async (w, s) =>
        {
            if (s.FeePosition != before.FeePosition || s.TermPosition != before.TermPosition || s.Position != before.Position) return (s, false);
            var queue = s.Outbox.ToList();
            if (pending != null)
            {
                if (pending.User != grant.User || pending.Stamp != grant.Stamp) throw new LicenseDenied();
                if (page.Result == "accepted") queue.Remove(pending);
                else if (page.Result == "conflict" && page.Conflict is { } other && other.Id == pending.Edit.Id && other.Tenant == scope.Tenant && other.Branch == scope.Branch)
                    queue[queue.IndexOf(pending)] = pending with { Conflict = other };
                else if (page.Result != "conflict") throw new LicenseDenied();
            }
            foreach (var m in page.Members)
            {
                if (m.Tenant != scope.Tenant || m.Branch != scope.Branch) throw new LicenseDenied();
                var at = queue.FindIndex(x => x.Edit.Id == m.Id);
                if (at >= 0) { if (queue[at].Conflict != null) queue[at] = queue[at] with { Conflict = m }; continue; }
                await Store(w, m);
            }
            foreach (var slot in page.Slots) await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.member_slots(tenant,id,branch,installation) VALUES({scope.Tenant},{slot},{scope.Branch},{scope.Installation}) ON CONFLICT DO NOTHING
 """, ct);
            var position = s.TermPosition;
            if (page.Terms is { } terms)
            {
                if (terms.Length > 16 || !lease.Allows("memberships", clock.GetUtcNow()) || !grant.Permissions.Contains("memberships.view")) throw new LicenseDenied();
                foreach (var row in terms)
                {
                    var e = row.Decode();
                    if (e.Tenant != scope.Tenant || e.Branch != scope.Branch || row.Revision <= position) throw new LicenseDenied();
                    if (e.Member is { } id && !await MemberApi.Rows(w).AnyAsync(x => x.Id == id && x.Branch == scope.Branch, ct)) break;
                    await MemberApi.Append(w, e, row.Revision);
                    position = row.Revision;
                }
            }
            var queued = s.Term;
            if (send != null && queued == send) queued = page.Decision switch { "accepted" => null, "conflict" => send with { Conflict = true }, _ => throw new LicenseDenied() };
            var cursor = s.FeePosition;
            if (page.Finance is { } fees)
            {
                if (!lease.Allows("finance", clock.GetUtcNow()) || fees.Length > 8 || page.Terms == null) throw new LicenseDenied();
                foreach (var row in fees)
                {
                    var e = row.Decode();
                    var c = e.Command;
                    if (e.Tenant != scope.Tenant || c.Branch != scope.Branch || row.Revision <= cursor || e.Journal.Sum(j => j.Debit) != e.Journal.Sum(j => j.Credit)) throw new LicenseDenied();
                    if (e.Entry==null&&!await MemberApi.Rows(w).AnyAsync(x => x.Id == c.Member && x.Branch == scope.Branch, ct)) break;
                    if (e.Period is { } period && !await w.Db.Database.SqlQuery<bool>($"SELECT EXISTS(SELECT FROM public.membership_events WHERE operation={period} AND member={c.Member}) AS \"Value\"").SingleAsync(ct)) break;
                    var prior = await w.Db.Database.SqlQuery<string>($"SELECT data::text AS \"Value\" FROM public.member_finance WHERE operation={c.Operation} AND revision={row.Revision}").SingleOrDefaultAsync(ct);
                    if (prior == null) await MemberApi.InsertFee(w, e, row.Revision);
                    else if (MemberApi.Hash(new FeeRow(row.Revision, prior).Decode()) != MemberApi.Hash(e)) throw new LicenseDenied();
                    cursor = row.Revision;
                }
            }
            return (new Replica(page.Position, page.Grant, queue.ToArray(), position, queued, cursor), true);
        }, ct);
    }
}
