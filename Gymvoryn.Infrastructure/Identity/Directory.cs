using Gymvoryn.Domain.Organizations;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record GymRow(Guid Id, string Code, string Name, int Status, long Version,
    string Email, string Currency, string Zone, string? Settings, Guid? DefaultBranch, bool? OwnerActive, DateTimeOffset CreatedAtUtc);
internal sealed record TenantMonth(DateOnly Month, int Count);
internal sealed record SiteRow(Guid Id, string Code, string Name, string Address, string? Phone, string? TimeZoneId, int Status, long Version);
internal sealed record EditGym(long Version, GymInput Gym);
internal sealed record EditSite(long Version, BranchInput Branch);
internal sealed record Transition(long Version, string Action);
internal sealed class MissingGym : Exception;

internal sealed partial class IdentityService
{
    private static IQueryable<GymRow> DirectoryRows(IdentityWork w) => w.Db.Database.SqlQueryRaw<GymRow>("""
        SELECT "Id","Code","Details_Name" AS "Name","Status","Version","Details_ContactEmail" AS "Email",
            "Details_Currency" AS "Currency","Details_TimeZoneId" AS "Zone",preferences::text AS "Settings",default_branch AS "DefaultBranch",
            CASE WHEN founding_owner IS NULL THEN NULL ELSE coalesce(owner_active,false) END AS "OwnerActive",
            "CreatedAtUtc" FROM public."Tenants"
        """);

    internal Task<object> Directory(string? search, int? status, int? page, CancellationToken ct) =>
        WithSession<object>(async (w, actor, _) =>
        {
            if (!w.Platform) throw new AccessDenied();
            if (search?.Length > 150 || status is < 0 or > 4 || page is < 1 or > 1000000) throw new InvalidInput();
            var rows = DirectoryRows(w);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToUpperInvariant();
                rows = rows.Where(x => x.Name.ToUpper().Contains(term) || x.Code.Contains(term));
            }
            if (status == 4) rows = rows.Where(x => x.Status == 1 && x.OwnerActive == false);
            else if (status > 0) rows = rows.Where(x => x.Status == status);
            return new
            {
                total = await rows.CountAsync(ct),
                items = await rows.OrderByDescending(x => x.CreatedAtUtc)
                .ThenBy(x => x.Id).Skip(((page ?? 1) - 1) * 15).Take(15)
                .Select(x => new { x.Id, x.Code, x.Name, x.Status, x.OwnerActive, x.CreatedAtUtc }).ToArrayAsync(ct)
            };
        }, ct);

    internal Task<object> Statistics(CancellationToken ct) => WithSession<object>(async (w, actor, _) =>
    {
        if (!w.Platform) throw new AccessDenied();
        var rows = DirectoryRows(w);
        var branches = await w.Db.Database.SqlQueryRaw<long>(
            "SELECT public.directory_branch_total() AS \"Value\"").SingleAsync(ct);
        var today=DateOnly.FromDateTime(Now.UtcDateTime);
        var firstMonth=new DateOnly(today.Year,today.Month,1).AddMonths(-11);
        var firstMonthUtc=new DateTimeOffset(firstMonth.ToDateTime(TimeOnly.MinValue),TimeSpan.Zero);
        var monthly=await w.Db.Database.SqlQuery<TenantMonth>($"""
            SELECT date_trunc('month',"CreatedAtUtc" AT TIME ZONE 'UTC')::date AS "Month",count(*)::integer AS "Count"
            FROM public."Tenants" WHERE "CreatedAtUtc">={firstMonthUtc}
            GROUP BY date_trunc('month',"CreatedAtUtc" AT TIME ZONE 'UTC')::date ORDER BY 1
            """).ToArrayAsync(ct);
        var growthMap=monthly.ToDictionary(x=>x.Month,x=>x.Count);
        return new
        {
            total = await rows.CountAsync(ct),
            active = await rows.CountAsync(x => x.Status == 1, ct),
            pending = await rows.CountAsync(x => x.Status == 1 && x.OwnerActive == false, ct),
            suspended = await rows.CountAsync(x => x.Status == 2, ct),
            branches,
            growth=Enumerable.Range(0,12).Select(offset=>
            {
                var month=firstMonth.AddMonths(offset);
                return new {month,tenants=growthMap.GetValueOrDefault(month)};
            }).ToArray(),
            recent = await rows.OrderByDescending(x => x.CreatedAtUtc).Take(5)
                .Select(x => new { x.Id, x.Name, x.CreatedAtUtc }).ToArrayAsync(ct)
        };
    }, ct);

    private async Task<Guid> TargetGym(IdentityWork w, Guid? target)
    {
        if (target.HasValue != w.Platform || store.Local) throw new AccessDenied();
        var id = target ?? w.Scope;
        await ScopeBranches(w, id);
        return id;
    }

    internal Task<object> Profile(Guid? target, CancellationToken ct) => WithSession<object>(async (w, actor, _) =>
    {
        var id = await TargetGym(w, target);
        if(!w.Platform)await LicenseApi.Demand(w,id,"settings",Now,true);
        var gym = await DirectoryRows(w).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new MissingGym();
        var history = await w.Db.Set<SecurityEvent>().Where(x => x.ScopeId == w.Scope && x.Subject == id &&
            x.Action.StartsWith("tenant.")).OrderByDescending(x => x.AtUtc)
            .Select(x => new { x.Action, x.AtUtc }).Take(50).ToArrayAsync(ct);
        return new { gym, history };
    }, ct);

    internal Task<SiteRow[]> Sites(Guid? target, CancellationToken ct) => WithSession(async (w, actor, _) =>
    {
        var id = await TargetGym(w, target);
        if(!w.Platform)await LicenseApi.Demand(w,id,"branches",Now,true);
        var sites = w.Db.Database.SqlQuery<SiteRow>($"""
            SELECT "Id","Code","Name","Address",phone AS "Phone",time_zone_id AS "TimeZoneId","Status","Version"
            FROM public."Branches" WHERE "TenantId"={id}
            """);
        if (!w.Platform && actor.Role != "GymOwner")
        {
            var allowed = request.Principal!.Branches;
            sites = sites.Where(x => allowed.Contains(x.Id) && x.Status == 1);
        }
        return await sites.OrderBy(x => x.Code).ToArrayAsync(ct);
    }, ct);

    private static int NextState(int current, string action) => (current, action) switch
    {
        (1, "suspend") => 2,
        (2, "activate") => 1,
        (1 or 2, "close") => 3,
        _ => throw new InvalidInput()
    };

    private static void Check(int affected)
    {
        if (affected != 1) throw new DbUpdateConcurrencyException();
    }

    internal Task<object> UpdateGym(Guid? target, EditGym? edit, Transition? change, CancellationToken ct) =>
        WithSession<object>(async (w, actor, _) =>
        {
            var id = await TargetGym(w, target);
            if (!w.Platform && (change != null || actor.Role != "GymOwner")) throw new AccessDenied();
            if (change != null)
            {
                var current = await DirectoryRows(w).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new MissingGym();
                var status = NextState(current.Status, change.Action);
                Check(await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public."Tenants" SET "Status"={status},"Version"="Version"+1,"UpdatedAtUtc"=now()
                    WHERE "Id"={id} AND "Version"={change.Version} AND "Status"={current.Status}
                    """, ct));
                w.Record("tenant." + change.Action, id);
            }
            else
            {
                if(!w.Platform)await LicenseApi.Demand(w,id,"settings",Now);
                var details = edit?.Gym?.Validate() ?? throw new InvalidInput();
                var preferred = edit.Gym.DefaultBranch;
                if (preferred.HasValue && !await w.Db.Database.SqlQuery<Guid>($"""
                    SELECT "Id" AS "Value" FROM public."Branches"
                    WHERE "TenantId"={id} AND "Id"={preferred} AND "Status"=1
                    """).AnyAsync(ct)) throw new InvalidInput();
                var settings = JsonSerializer.Serialize(edit.Gym.Preferences, JsonSerializerOptions.Web);
                Check(await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public."Tenants" SET "Details_Name"={details.Name},"Details_ContactEmail"={details.ContactEmail},
                    "Details_Currency"={details.Currency},"Details_TimeZoneId"={details.TimeZoneId},
                    preferences={settings}::jsonb,default_branch={preferred},"Version"="Version"+1,"UpdatedAtUtc"=now()
                    WHERE "Id"={id} AND "Version"={edit.Version} AND "Status"=1
                    """, ct));
                w.Record("tenant.updated", id);
            }
            return new { id };
        }, ct);

    internal Task<object> UpdateSite(Guid? target, Guid? site, EditSite? edit, Transition? change, CancellationToken ct) =>
        WithSession<object>(async (w, actor, _) =>
        {
            var id = await TargetGym(w, target);
            if (!w.Platform && actor.Role != "GymOwner") throw new AccessDenied();
            if(!w.Platform)await LicenseApi.Demand(w,id,"branches",Now);
            var db = w.Db.Database;
            if (!(await db.SqlQuery<Guid>($"""
                SELECT "Id" AS "Value" FROM public."Tenants" WHERE "Id"={id} AND "Status"=1 FOR SHARE
                """).ToArrayAsync(ct)).Any()) throw new MissingGym();
            if (change != null)
            {
                var current = await db.SqlQuery<int>($"""
                    SELECT "Status" AS "Value" FROM public."Branches" WHERE "TenantId"={id} AND "Id"={site}
                    """).SingleOrDefaultAsync(ct);
                if (current == 0) throw new MissingGym();
                var status = NextState(current, change.Action);
                Check(await db.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public."Branches" SET "Status"={status},"Version"="Version"+1,"UpdatedAtUtc"=now()
                    WHERE "TenantId"={id} AND "Id"={site} AND "Version"={change.Version} AND "Status"={current}
                    """, ct));
                w.Record("branch." + change.Action, site);
            }
            else
            {
                var input = edit?.Branch ?? throw new InvalidInput();
                if (string.IsNullOrWhiteSpace(input.Code)) throw new InvalidInput();
                if (site == null)
                {
                    // IdentityStore already established transaction RLS and locked this active parent.
                    // Its separate context has no business unit-of-work query scope.
                    var parent = await w.Db.Tenants.IgnoreQueryFilters().AsNoTracking()
                        .SingleAsync(x => x.Id == id && x.Status == TenantStatus.Active, ct);
                    await CommercialApi.RequireCapacity(w, id, false, Now);
                    var branch = parent.OpenBranch(input.Name, input.Address, input.Code);
                    await InsertBranch(w, branch, input.Phone, input.TimeZoneId);
                    site = branch.Id;
                }
                else
                {
                    var name = Credentials.Text(input.Name, 150);
                    var address = Credentials.Text(input.Address, 300);
                    var phone = input.Phone == null ? null : GymPreferences.ValidatePhone(input.Phone);
                    var branchTimeZone = BranchTimeZone.Validate(input.TimeZoneId);
                    var updateTimeZone = input.TimeZoneId is not null;
                    Check(await db.ExecuteSqlInterpolatedAsync($"""
                        UPDATE public."Branches" SET "Name"={name},"Address"={address},phone={phone},
                        time_zone_id=CASE WHEN {updateTimeZone} THEN {branchTimeZone} ELSE time_zone_id END,
                        "Version"="Version"+1,"UpdatedAtUtc"=now() WHERE "Id"={site} AND "TenantId"={id}
                        AND "Status"=1 AND "Version"={edit.Version} AND "Code"={input.Code}
                        """, ct));
                    w.Record("branch.updated", site);
                }
            }
            return new { id = site };
        }, ct);
}
