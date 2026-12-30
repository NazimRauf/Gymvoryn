using Gymvoryn.Devices.Core;
using Gymvoryn.Domain.Members;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record AccessPreview(Guid Branch, Guid Controller, Guid Member, int Door, string Area, DateTime At);
internal sealed record PanelDirectory(Guid Controller, Guid Installation, string Name, string Model, bool Enabled, AccessPlan? Plan);
internal sealed record AccessRecord(Guid Controller, Guid Operation, int Version, string Data, long Revision);

internal static partial class MemberApi
{
    private static async Task ActivePanelInstallation(IdentityWork w,Guid branch,Guid installation,DateTimeOffset now)
    {
        if(!await w.Db.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT FROM public."Installations" i
              JOIN public.installation_keys k ON k.tenant=i."TenantId" AND k.installation=i."Id"
              WHERE i."TenantId"={w.Scope} AND i."BranchId"={branch} AND i."Id"={installation}
              AND i."Status"=1 AND k.valid_until>{now}) AS "Value"
            """).SingleAsync(w.Ct)) throw new AccessDenied();
    }

    private static async Task<PanelDirectory[]> Panels(IdentityWork w, Guid branch)
    {
        var rows = (await Activities(w).Where(x=>x.Branch==branch && (x.Kind=="register" || x.Kind=="edit"))
            .OrderByDescending(x=>x.Revision).ToArrayAsync(w.Ct)).Select(x=>x.Decode().Input)
            .DistinctBy(x=>x.Device ?? x.Operation);
        var plans = await w.Db.Database.SqlQuery<AccessRecord>($"""
            SELECT DISTINCT ON(controller) controller AS "Controller",operation AS "Operation",
                version AS "Version",body::text AS "Data", revision AS "Revision"
            FROM public.access_journal WHERE tenant={w.Scope} AND branch={branch} AND kind='policy'
            ORDER BY controller,version DESC
            """).ToArrayAsync(w.Ct);
        return rows.Where(x=>x.Configuration is {} c &&
            DeviceCatalog.Profiles.Any(p=>p.Vendor==c.Vendor && p.Model==c.Model && p.SupportsPlanning(c.Protocol)))
            .Select(x=>{
                var id=x.Device ?? x.Operation;
                var saved=plans.SingleOrDefault(p=>p.Controller==id);
                return new PanelDirectory(id,x.Installation!.Value,x.Configuration!.Name,x.Configuration.Model,
                    x.Enabled,saved==null ? null : JsonSerializer.Deserialize<AccessPlan>(saved.Data,Json));
            }).ToArray();
    }

    private static void MapAccess(WebApplication app)
    {
        MapVisits(app);
        MapEnrollment(app);
        var root=app.MapGroup("/api/v1/gym/access").WithMetadata(new Realm(false))
            .RequireAuthorization("devices.configure");
        root.MapGet("",(Guid branch,int? page,IdentityStore store,RequestIdentity user,TimeProvider clock,CancellationToken ct)=>
            Run(store,user,clock,false,async (w,p,allowed)=>{
                if(!allowed.Contains(branch) || p.Role=="Trainer") throw new AccessDenied();
                if(page is <1 or >100000) throw new InvalidInput();
                var panels=await Panels(w,branch);
                var events=await w.Db.Database.SqlQuery<AccessRecord>($"""
                    SELECT controller AS "Controller",operation AS "Operation",version AS "Version",
                        body::text AS "Data",revision AS "Revision" FROM public.access_journal
                    WHERE tenant={w.Scope} AND branch={branch} AND kind='event'
                    ORDER BY revision DESC LIMIT 26 OFFSET {((page??1)-1)*25}
                    """).ToArrayAsync(ct);
                return new { panels, events=events.Take(25).Select(x=>JsonSerializer.Deserialize<JsonElement>(x.Data)),
                    more=events.Length>25 };
            },ct,"devices"));
        root.MapPost("",(AccessPlan input,IdentityStore store,RequestIdentity user,TimeProvider clock,CancellationToken ct)=>
            Run(store,user,clock,true,async (w,p,allowed)=>{
                if(!allowed.Contains(input.Branch) || p.Role!="GymOwner") throw new AccessDenied();
                await LockFees(w);
                var panel=(await Panels(w,input.Branch)).SingleOrDefault(x=>x.Controller==input.Controller);
                if(panel==null || !panel.Enabled || panel.Installation!=input.Installation) throw new AccessDenied();
                await ActivePanelInstallation(w,input.Branch,panel.Installation,clock.GetUtcNow());
                var profile=DeviceCatalog.Profiles.Single(x=>x.LogicalPanel && x.Model==panel.Model);
                if((input.Slots?.Length??0)>Math.Clamp(app.Configuration.GetValue("Access:MaxSlots",128),1,256)
                    || !input.Valid(profile)) throw new InvalidInput();
                var data=JsonSerializer.Serialize(input,Json);
                if(System.Text.Encoding.UTF8.GetByteCount(data)>32768) throw new InvalidInput();
                if(panel.Plan?.Operation==input.Operation && data==JsonSerializer.Serialize(panel.Plan,Json)) return input;
                if(input.Version!=(panel.Plan?.Version??0)+1) throw new DbUpdateConcurrencyException();
                foreach(var id in input.Groups.Where(g=>g.Member.HasValue).Select(g=>g.Member!.Value).Distinct())
                    await Get(w,id,[input.Branch]);
                if(input.Groups.Any(g=>g.Package!=null))
                {
                    var packages=(await Events(w,input.Branch).ToArrayAsync(ct)).Select(x=>x.Decode().Plan).OfType<MembershipPlanVersion>().ToArray();
                    if(input.Groups.Any(g=>g.Package!=null && !packages.Any(v=>v.Code==g.Package && v.Version==g.PackageVersion))) throw new InvalidInput();
                }
                await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO public.access_journal(tenant,branch,installation,controller,operation,kind,version,actor,body)
                    VALUES({w.Scope},{input.Branch},{input.Installation},{input.Controller},{input.Operation},
                        'policy',{input.Version},{p.UserId},{data}::jsonb)
                    """,ct);
                w.Record("devices.access_policy",input.Operation);
                return input;
            },ct,"devices"));
        root.MapPost("/preview",(AccessPreview input,IdentityStore store,RequestIdentity user,TimeProvider clock,CancellationToken ct)=>
            Run(store,user,clock,true,async (w,p,allowed)=>{
                if(!allowed.Contains(input.Branch) || p.Role!="GymOwner") throw new AccessDenied();
                if(input.At.Kind!=DateTimeKind.Unspecified || input.At.Year is <2000 or >2100) throw new InvalidInput();
                var panel=(await Panels(w,input.Branch)).SingleOrDefault(x=>x.Controller==input.Controller);
                if(panel==null || !panel.Enabled || panel.Plan==null) throw new AccessDenied();
                await ActivePanelInstallation(w,input.Branch,panel.Installation,clock.GetUtcNow());
                var plan=panel.Plan;
                var account=await Get(w,input.Member,[input.Branch]);
                var day=DateOnly.FromDateTime(input.At);
                var zone=TimeZoneInfo.FindSystemTimeZoneById(await w.Db.Database.SqlQueryRaw<string>(
                    """SELECT "Details_TimeZoneId" AS "Value" FROM public."Tenants" """).SingleAsync(ct));
                if(zone.IsInvalidTime(input.At) || zone.IsAmbiguousTime(input.At)) throw new InvalidInput();
                var balances=await Settled(w,input.Branch,input.Member,day);
                var terms=(await Events(w,input.Branch).ToArrayAsync(ct)).Select(x=>x.Decode())
                    .Where(x=>x.Member==input.Member && x.Term!=null).Reverse().DistinctBy(x=>x.Term!.Id)
                    .Select(x=>x.Term!).ToArray();
                var term=terms.FirstOrDefault(t=>t.Status(day)=="Active") ?? terms.FirstOrDefault();
                var paid=term!=null && balances.TryGetValue(term.Id,out var balance) &&
                    (term.Plan.Settlement ?? new SettlementPolicy(0,0,0,0)).Satisfied(balance,day);
                var check=term==null ? "no_membership" : MembershipEligibility.Check(account,input.Branch,term,input.At,paid).Reason;
                var access=plan.Evaluate(input.Branch,input.Member,term?.Plan.Code,input.Door,input.Area,input.At,"eligible",term?.Plan.Version);
                var reason=plan.Evaluate(input.Branch,input.Member,term?.Plan.Code,input.Door,input.Area,input.At,check,term?.Plan.Version);
                if(reason=="eligible")
                {
                    var visit=await CheckVisit(w,input.Branch,input.Member,new(Guid.NewGuid(),day,TimeZoneInfo.ConvertTimeToUtc(input.At,zone)));
                    if(visit!="reentry") reason=visit;
                }
                var profile=DeviceCatalog.Profiles.Single(x=>x.LogicalPanel && x.Model==panel.Model);
                var now=clock.GetUtcNow();
                var end=term?.End.ToDateTime(TimeOnly.MinValue);
                var expiry=end.HasValue && !zone.IsInvalidTime(end.Value) && !zone.IsAmbiguousTime(end.Value)
                    ? new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(end.Value,zone)) : now;
                var deployment=PermissionPlan.Compile(profile,plan,1,now,expiry,TimeSpan.FromHours(1),
                    term?.Plan.Visits!=null || await LatestSetting(w,input.Branch,input.Member,"visits")!=null);
                w.Record("devices.access_preview",plan.Operation);
                return new { plan.Version,reason,access,deployment,branchAuthorized=true,zone=zone.Id,
                    membership=term?.Status(day) ?? "None",payment=term==null?"Unknown":!term.Plan.RequireSettlement?"Not required":paid?"Satisfied":"Unverified",
                    result=reason=="eligible"?"Eligible":reason.EndsWith("_unverified",StringComparison.Ordinal)?"Verification required":"Denied" };
            },ct,"devices"));
    }
}
