using Gymvoryn.Devices.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Gymvoryn.Infrastructure.Identity;

internal static partial class MemberApi
{
    private static void MapEnrollment(WebApplication app)
    {
        var root=app.MapGroup("/api/v1/gym/access/enrollment").WithMetadata(new Realm(false))
            .RequireAuthorization("devices.configure");
        root.MapGet("/readiness",(Guid branch,int page,IdentityStore store,RequestIdentity user,TimeProvider clock,CancellationToken ct)=>
            Run(store,user,clock,false,async(w,p,allowed)=>{
                if(!allowed.Contains(branch) || p.Role=="Trainer") throw new AccessDenied();
                if(page is <1 or >100000) throw new InvalidInput();
                var rows=await w.Db.Database.SqlQuery<string>($"""
                    SELECT payload::text AS "Value" FROM public.device_activity WHERE tenant={w.Scope}
                    AND branch={branch} AND kind='register' ORDER BY revision LIMIT 21 OFFSET {(page-1)*20}
                    """).ToArrayAsync(ct);
                var panels=await Panels(w,branch);
                var results=new List<object>();
                foreach(var json in rows.Take(20))
                {
                    var input=JsonSerializer.Deserialize<ActivityResult>(json,Json)!.Input;
                    var current=await DeviceRegistration(w,branch,input with {Device=input.Operation});
                    var device=current.Configuration!;
                    var profile=DeviceCatalog.Profiles.Single(x=>x.Vendor==device.Vendor && x.Model==device.Model);
                    var plan=panels.SingleOrDefault(x=>x.Controller==input.Operation)?.Plan;
                    var latest=await w.Db.Database.SqlQuery<DateTimeOffset?>($"""
                        SELECT max(recorded) AS "Value" FROM public.simulation_log WHERE tenant={w.Scope}
                        AND branch={branch} AND installation={input.Installation} AND device={input.Operation}
                        AND kind='scan'
                        """).SingleAsync(ct);
                    results.Add(new {id=input.Operation,device.Name,device.Model,device.Vendor,device.Zone,current.Enabled,
                        evidence=CapabilityMatrix.For(profile),profile.HardwareEvidence,desired=plan?.Version,
                        lastSyntheticReceipt=latest});
                }
                return new {rows=results,more=rows.Length>20};
            },ct,"devices"));
        root.MapGet("",(Guid branch,Guid member,int page,IdentityStore store,RequestIdentity user,TimeProvider clock,CancellationToken ct)=>
            Run(store,user,clock,false,async(w,p,allowed)=>{
                if(!allowed.Contains(branch) || p.Role!="GymOwner") throw new AccessDenied();
                if(page is <1 or >100000) throw new InvalidInput();
                await Get(w,member,[branch]);
                var mappings=await Activities(w).Where(x=>x.Branch==branch && x.Kind=="map" && x.Member==member)
                    .OrderBy(x=>x.Revision).Skip((page-1)*20).Take(21).ToArrayAsync(ct);
                var rows=new List<object>();
                foreach(var mapping in mappings.Take(20))
                {
                    var input=mapping.Decode().Input;
                    var current=await DeviceRegistration(w,branch,input);
                    var device=current.Configuration!;
                    var prior=await LatestSetting(w,branch,input.Operation,"enrollment");
                    var state=prior==null?null:JsonSerializer.Deserialize<EnrollmentRecord>(prior.Body,Json);
                    rows.Add(new {mapping=input.Operation,input.Device,input.Code,device.Name,device.Model,
                        device.Vendor,current.Enabled,status=(state?.Status??EnrollmentStatus.NotEnrolled).ToString(),
                        revision=state?.Revision??0,methods=state?.Request.Methods,card=state?.Request.Card,
                        syntheticMethods=EnrollmentRecord.All});
                }
                return new {rows,more=mappings.Length>20};
            },ct,"devices"));
        root.MapPost("",(EnrollmentRequest input,IdentityStore store,RequestIdentity user,TimeProvider clock,CancellationToken ct)=>
            Run(store,user,clock,true,async(w,p,allowed)=>{
                if(!allowed.Contains(input.Branch) || p.Role!="GymOwner") throw new AccessDenied();
                await LockFees(w);
                var row=await Activities(w).SingleOrDefaultAsync(x=>x.Operation==input.Mapping &&
                    x.Kind=="map" && x.Branch==input.Branch,ct) ?? throw new AccessDenied();
                var map=row.Decode().Input;
                await Get(w,map.Member!.Value,[input.Branch]);
                var registration=await DeviceRegistration(w,input.Branch,map);
                if(!registration.Enabled && input.Action!="revoke") throw new AccessDenied();
                await ActivePanelInstallation(w,input.Branch,map.Installation!.Value,clock.GetUtcNow());
                var prior=await LatestSetting(w,input.Branch,input.Mapping,"enrollment");
                var previous=prior==null?null:JsonSerializer.Deserialize<EnrollmentRecord>(prior.Body,Json);
                if(previous?.Request==input) return previous;
                if(input.Expected!=(prior?.Version??0)) throw new DbUpdateConcurrencyException();
                EnrollmentRecord next;
                try { next=EnrollmentRecord.Apply(previous,input,EnrollmentRecord.All); }
                catch(InvalidDataException) { throw new InvalidInput(); }
                if(input.Card.HasValue && await w.Db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT FROM public.access_settings WHERE tenant={w.Scope}
                      AND kind='enrollment' AND mapping<>{input.Mapping}
                      AND body->'request'->>'card'={input.Card.Value.ToString()}) AS "Value"
                    """).SingleAsync(ct)) throw new DbUpdateConcurrencyException();
                var body=JsonSerializer.Serialize(next,Json);
                await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO public.access_settings(tenant,branch,member,operation,actor,version,kind,body,installation,mapping)
                    VALUES({w.Scope},{input.Branch},{map.Member},{input.Operation},{p.UserId},{next.Revision},
                        'enrollment',{body}::jsonb,{map.Installation},{map.Operation})
                    """,ct);
                w.Record("devices.enrollment_"+input.Action,input.Operation);
                return next;
            },ct,"devices"));
    }

    private static async Task<ActivityInput> DeviceRegistration(IdentityWork w,Guid branch,ActivityInput mapping)
    {
        var latest=await w.Db.Database.SqlQuery<string>($"""
            SELECT payload::text AS "Value" FROM public.device_activity WHERE tenant={w.Scope}
            AND branch={branch} AND installation={mapping.Installation}
            AND coalesce(device,operation)={mapping.Device} AND kind IN ('register','edit')
            ORDER BY revision DESC LIMIT 1
            """).SingleOrDefaultAsync(w.Ct) ?? throw new AccessDenied();
        return JsonSerializer.Deserialize<ActivityResult>(latest,Json)!.Input;
    }
}
