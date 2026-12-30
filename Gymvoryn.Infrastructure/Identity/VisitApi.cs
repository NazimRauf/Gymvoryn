using Gymvoryn.Devices.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record VisitChange(Guid Branch,Guid Operation,Guid Member,int Expected,VisitLimits Limits);
internal sealed record SettingRow(Guid Operation,int Version,string Body);
internal static partial class MemberApi
{
    private static Task<SettingRow?> LatestSetting(IdentityWork w,Guid branch,Guid subject,string kind) =>
        w.Db.Database.SqlQuery<SettingRow>($"""
            SELECT operation AS "Operation",version AS "Version",body::text AS "Body"
            FROM public.access_settings WHERE tenant={w.Scope} AND branch={branch} AND kind={kind}
            AND coalesce(mapping,member)={subject} ORDER BY version DESC LIMIT 1
            """).SingleOrDefaultAsync(w.Ct);

    private static async Task<string> CheckVisit(IdentityWork w,Guid branch,Guid member,CountedVisit proposed)
    {
        var row=await LatestSetting(w,branch,member,"visits");
        if(row==null) return "eligible";
        var limits=JsonSerializer.Deserialize<VisitLimits>(row.Body,Json)!;
        var start=new DateOnly(proposed.Day.Year,proposed.Day.Month,1).AddDays(-7);
        var history=await w.Db.Database.SqlQuery<CountedVisit>($"""
            SELECT a.operation AS "Operation",a.day AS "Day",a.at_utc AS "At"
            FROM public.device_activity a WHERE a.tenant={w.Scope} AND a.branch={branch}
            AND a.member={member} AND a.kind='in' AND a.day>={start}
            AND a.payload->>'status' IN ('Recorded','Overridden')
            AND NOT EXISTS (SELECT FROM public.device_activity c WHERE c.tenant=a.tenant
                AND c.branch=a.branch AND c.target=a.operation AND c.kind='correct')
            """).ToArrayAsync(w.Ct);
        return limits.Check(history,proposed);
    }

    private static void MapVisits(WebApplication app)
    {
        var root=app.MapGroup("/api/v1/gym/access/visits").WithMetadata(new Realm(false))
            .RequireAuthorization("devices.configure");
        root.MapGet("",(Guid branch,Guid member,IdentityStore store,RequestIdentity user,TimeProvider clock,CancellationToken ct)=>
            Run(store,user,clock,false,async(w,p,allowed)=>{
                if(!allowed.Contains(branch) || p.Role!="GymOwner") throw new AccessDenied();
                await Get(w,member,[branch]);
                var row=await LatestSetting(w,branch,member,"visits");
                return new {version=row?.Version??0, limits=row==null?new VisitLimits():JsonSerializer.Deserialize<VisitLimits>(row.Body,Json)};
            },ct,"devices"));
        root.MapPost("",(VisitChange input,IdentityStore store,RequestIdentity user,TimeProvider clock,CancellationToken ct)=>
            Run(store,user,clock,true,async(w,p,allowed)=>{
                if(!allowed.Contains(input.Branch) || p.Role!="GymOwner") throw new AccessDenied();
                if(input.Limits==null || !input.Limits.Valid || input.Operation==Guid.Empty) throw new InvalidInput();
                await LockFees(w);
                await Get(w,input.Member,[input.Branch]);
                var prior=await LatestSetting(w,input.Branch,input.Member,"visits");
                if(prior?.Operation==input.Operation && input.Expected==prior.Version-1 &&
                    JsonSerializer.Deserialize<VisitLimits>(prior.Body,Json)==input.Limits) return input;
                if(input.Expected!=(prior?.Version??0)) throw new DbUpdateConcurrencyException();
                var body=JsonSerializer.Serialize(input.Limits,Json);
                await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO public.access_settings(tenant,branch,member,operation,actor,version,kind,body)
                    VALUES({w.Scope},{input.Branch},{input.Member},{input.Operation},{p.UserId},{input.Expected+1},'visits',{body}::jsonb)
                    """,ct);
                w.Record("devices.visit_limits",input.Operation);
                return input;
            },ct,"devices"));
    }
}
