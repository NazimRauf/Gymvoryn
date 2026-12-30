using Gymvoryn.Domain.Members;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Security.Cryptography;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record MemberEdit(Guid Operation, Guid Id, Guid Branch, long Expected, string Action,
 MemberProfile? Profile = null, DateOnly? Registered = null, MemberStatus? Status = null, string? Reason = null, bool Reviewed = false);
internal sealed record MemberRow(Guid Tenant, Guid Id, Guid Branch, DateOnly Registered, int Status, long Version, string Data)
{
    public Member Decode() => new(Tenant, Id, Branch, Registered, (MemberStatus)Status, Version, JsonSerializer.Deserialize<MemberProfile>(Data, JsonSerializerOptions.Web)!);
}
internal sealed record MemberEvent(Guid Actor, DateTimeOffset At, string Action, string? Reason, int? Previous, int Status, long Version);
internal sealed record MemberFileInfo(Guid Id, string Category, DateTimeOffset Created, string Digest);
internal sealed record MemberReceipt(Guid Member, string Digest, Guid Actor);
internal sealed record MemberCount(Guid Branch, int Total, int Active, int Inactive, int Recent);

internal static partial class MemberApi
{
    internal static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;
    internal static string Hash<T>(T data) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data, Json)));
    internal static IQueryable<MemberRow> Rows(IdentityWork w) => w.Db.Database.SqlQueryRaw<MemberRow>("""
 SELECT tenant AS "Tenant",id AS "Id",branch AS "Branch",registered AS "Registered",status AS "Status",
 version AS "Version",profile::text AS "Data" FROM public.members
 """);
    internal static async Task<T> Run<T>(IdentityStore store, RequestIdentity identity, TimeProvider clock, bool write,
    Func<IdentityWork, Principal, Guid[], Task<T>> body, CancellationToken ct,string feature="members")
    {
        if (identity.Principal is not { TenantId: Guid t } user || store.Local || t == Guid.Empty) throw new AccessDenied();
        return await store.Run(t, identity.OperationId, async w =>
        {
            w.Actor = user.UserId;
            if (!await w.ActiveTenant()) throw new AccessDenied();
            var day = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            var policy = LicenseApi.Policy(await LicenseApi.Load(w, t));
            var account = (await CommercialApi.Read(w, t, day)).Single();
            if ((write || (feature is "finance" or "reports") && account.Entitlement != null) && (account.Entitlement?.Plan.Features.Contains(feature) != true || policy?.Features.Contains(feature) != true)
            || !write && account.Entitlement == null && policy?.ReadExpired != true) throw new AccessDenied();
            var branches = await w.Branches();
            return await body(w, user, user.Role == "GymOwner" ? branches : branches.Intersect(user.Branches).ToArray());
        }, ct);
    }
    internal static async Task Capacity(IdentityWork w, DateOnly day)
    {
        var plan = (await CommercialApi.Read(w, w.Scope, day)).Single().Entitlement?.Plan ?? throw new AccessDenied();
        var used = await w.Db.Database.SqlQueryRaw<long>("""
 SELECT (SELECT count(*) FROM public.members)+(SELECT count(*) FROM public.member_slots WHERE NOT spent) AS "Value"
 """).SingleAsync(w.Ct);
        if (used >= plan.Members) throw new AccessDenied();
    }
    private static object View(Member m, Principal user) => new
    {
        m.Id,
        m.Number,
        m.Registered,
        m.Branch,
        m.Status,
        m.Version,
        m.Profile.Name,
        Profile = user.Role is "Trainer" or "Accountant" ? null : m.Profile
    };
    internal static async Task<Member> Get(IdentityWork w, Guid id, Guid[] branches)
    {
        var row = await Rows(w).SingleOrDefaultAsync(x => x.Id == id && branches.Contains(x.Branch), w.Ct) ?? throw new MissingGym();
        return row.Decode();
    }
    internal static async Task<Member> Apply(IdentityWork w, MemberEdit c, Guid[] branches, DateOnly day, bool reserved = false, bool local = false)
    {
        var db = w.Db.Database;
        if (c.Id == Guid.Empty || c.Operation == Guid.Empty || !branches.Contains(c.Branch) || w.Actor == null) throw new AccessDenied();
        var digest = Hash(c);
        var prior = await db.SqlQuery<MemberReceipt>($"""
 SELECT member AS "Member",digest AS "Digest",actor AS "Actor" FROM public.member_events WHERE operation={c.Operation}
 """).SingleOrDefaultAsync(w.Ct);
        if (prior != null)
        {
            if (prior.Digest != digest || prior.Actor != w.Actor) throw new DbUpdateConcurrencyException();
            return await Get(w, prior.Member, branches);
        }
        Member member;
        int? previous = null;
        if (c.Action == "create")
        {
            if (c.Expected != 0 || c.Profile == null || c.Status is not (MemberStatus.Active or MemberStatus.Inactive or MemberStatus.Pending)) throw new InvalidInput();
            member = new(w.Scope, c.Id, c.Branch, c.Registered ?? day, c.Status.Value, 1, c.Profile);
            if (!reserved) await Capacity(w, day);
        }
        else
        {
            var before = await Get(w, c.Id, branches);
            if (before.Version != c.Expected || before.Branch != c.Branch) throw new DbUpdateConcurrencyException();
            previous = (int)before.Status;
            member = c.Action switch
            {
                "edit" when c.Profile != null && before.Status != MemberStatus.Archived => before with { Profile = c.Profile, Version = before.Version + 1 },
                "status" when c.Status != null => before.Change(c.Status.Value, c.Reason!),
                "erasure-review" when before.Status == MemberStatus.Archived => before with { Version = before.Version + 1 },
                _ => throw new InvalidInput()
            };
        }
        member.Validate(day);
        var profile = member.Profile;
        var phone = MemberProfile.Digits(profile.Contact.Phone);
        if (c.Action is "create" or "edit" && !c.Reviewed && await db.SqlQuery<bool>($"""
 SELECT EXISTS(SELECT FROM public.members WHERE branch=ANY({branches}) AND id<>{member.Id}
 AND (phone={phone} OR lower(profile->>'name')=lower({profile.Name})
 OR lower(profile->'contact'->>'email')=lower({profile.Contact.Email}))) AS "Value"
 """).SingleAsync(w.Ct)) throw new DbUpdateConcurrencyException();
        var data = JsonSerializer.Serialize(profile, Json);
        if (c.Action == "create") await db.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.members(tenant,id,branch,number,registered,status,version,profile,phone)
 VALUES({w.Scope},{c.Id},{c.Branch},{member.Number},{member.Registered},{(int)member.Status},1,{data}::jsonb,{phone})
 """, w.Ct);
        else if (await db.ExecuteSqlInterpolatedAsync($"""
 UPDATE public.members SET status={(int)member.Status},version={member.Version},profile={data}::jsonb,phone={phone},updated=now()
 WHERE id={c.Id} AND branch={member.Branch} AND version={c.Expected}
 """, w.Ct) != 1) throw new DbUpdateConcurrencyException();
        await db.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.member_events(tenant,operation,member,branch,actor,action,reason,previous,status,version,digest)
 VALUES({w.Scope},{c.Operation},{member.Id},{member.Branch},{w.Actor},{c.Action},{(c.Action == "status" ? c.Reason : null)},
 {previous},{(int)member.Status},{member.Version},{digest})
 """, w.Ct);
        if (!local) w.Record("member." + c.Action, c.Id);
        return member;
    }

    internal static void MapMemberApi(this WebApplication app)
    {
        MapReports(app);
        MapBackups(app);
        MapMemberships(app);
        var root = app.MapGroup("/api/v1/gym/members").WithMetadata(new Realm(false)).RequireAuthorization("members.view");
        Files(root);
        root.MapGet("", (string? search, Guid? branch, int? status, DateOnly? registered, int? page, bool? export,
        IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) => Run(store, user, clock, false, async (w, p, allowed) =>
        {
            if (export == true && !p.Permissions.Contains("members.export")) throw new AccessDenied();
            var index = page ?? 1;
            if (index is < 1 or > 100000 || search?.Length > 120 || status is < 1 or > 5) throw new InvalidInput();
            var term = search?.Trim().ToLowerInvariant() ?? "";
            var digits = MemberProfile.Digits(term);
            var limited = p.Role is "Trainer" or "Accountant";
            var query = w.Db.Database.SqlQuery<MemberRow>($"""
 SELECT tenant AS "Tenant",id AS "Id",branch AS "Branch",registered AS "Registered",status AS "Status",
 version AS "Version",profile::text AS "Data" FROM public.members
 WHERE branch=ANY({allowed}) AND ({branch}::uuid IS NULL OR branch={branch}) AND ({status}::int IS NULL OR status={status})
 AND ({registered}::date IS NULL OR registered={registered}) AND
 ({term}='' OR strpos(lower(number),{term})>0 OR strpos(lower(profile->>'name'),{term})>0 OR
 (NOT {limited} AND (({digits}<>'' AND strpos(phone,{digits})>0) OR strpos(lower(profile->'contact'->>'email'),{term})>0)))
 """);
            var total = await query.CountAsync(ct);
            var rows = await query.OrderByDescending(x => x.Registered).ThenBy(x => x.Id).Skip((index - 1) * 20).Take(20).ToArrayAsync(ct);
            if (export == true) w.Record("member.export");
            return new { total, items = rows.Select(x => View(x.Decode(), p)) };
        }, ct));
        root.MapGet("/summary", (IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) => Run(store, user, clock, false, async (w, p, allowed) =>
        {
            var since = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-29);
            var counts = await w.Db.Database.SqlQuery<MemberCount>($"""
 SELECT branch AS "Branch",count(*)::int AS "Total",count(*) FILTER(WHERE status=2)::int AS "Active",
 count(*) FILTER(WHERE status=3)::int AS "Inactive",count(*) FILTER(WHERE registered>={since})::int AS "Recent"
 FROM public.members WHERE branch=ANY({allowed}) GROUP BY branch
 """).ToArrayAsync(ct);
            var recent = await Rows(w).Where(x => allowed.Contains(x.Branch)).OrderByDescending(x => x.Registered).ThenBy(x => x.Id).Take(5).ToArrayAsync(ct);
            return new { counts, recent = recent.Select(x => new { x.Id, x.Registered, x.Decode().Profile.Name }) };
        }, ct));
        root.MapPost("", (MemberEdit input, IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) => Run(store, user, clock, true, async (w, p, allowed) =>
        {
            var permission = input.Action == "create" ? "members.create" : input.Action == "erasure-review" || input.Status == MemberStatus.Archived ? "members.delete" : "members.update";
            if (!p.Permissions.Contains(permission)) throw new AccessDenied();
            var member = await Apply(w, input, allowed, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
            return View(member, p);
        }, ct));
        root.MapGet("/{id:guid}", (Guid id, IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) => Run(store, user, clock, false, async (w, p, allowed) =>
        {
            var member = await Get(w, id, allowed);
            var limited = p.Role is "Trainer" or "Accountant";
            var history = limited ? [] : await w.Db.Database.SqlQuery<MemberEvent>($"""
 SELECT actor AS "Actor",at AS "At",action AS "Action",reason AS "Reason",previous AS "Previous",status AS "Status",version AS "Version"
 FROM public.member_events WHERE member={id} ORDER BY revision DESC
 """).ToArrayAsync(ct);
            var files = limited ? [] : await w.Db.Database.SqlQuery<MemberFileInfo>($"""
 SELECT id AS "Id",category AS "Category",created AS "Created",digest AS "Digest" FROM public.member_files
 WHERE member={id} ORDER BY created DESC
 """).ToArrayAsync(ct);
            var gym = await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_Name" AS "Value" FROM public."Tenants" """).SingleAsync(ct);
            return new { member = View(member, p), history, files, gym };
        }, ct));
    }
}
