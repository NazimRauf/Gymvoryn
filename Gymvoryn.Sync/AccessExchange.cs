using Gymvoryn.Devices.Core;
using Gymvoryn.Infrastructure.Persistence;
using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Licensing;
using Microsoft.EntityFrameworkCore;
using static Gymvoryn.Sync.Protocol;

namespace Gymvoryn.Sync;

internal sealed partial class DeviceExchange
{
    private static Guid PanelId(PanelEvent e) =>
        new(Convert.FromHexString(Digest(new { e.Controller,e.EventId }))[..16]);

    private static IQueryable<DeviceLog> JournalRows(GymContext db,Binding s) =>
        db.Database.SqlQuery<DeviceLog>($"""
            SELECT controller AS "Device",operation AS "Operation",kind AS "Kind",body::text AS "Body",revision AS "Revision"
            FROM public.access_journal WHERE tenant={s.Tenant} AND installation={s.Installation} AND branch={s.Branch}
            """);

    private static async Task Journal(GymContext db, Binding s, Guid panel, Guid id, string kind,
        int version,string data,CancellationToken ct,long source=0)
    {
        if(source>0)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.access_journal(tenant,branch,installation,controller,operation,kind,version,actor,body,source_revision)
                VALUES({s.Tenant},{s.Branch},{s.Installation},{panel},{id},{kind},{version},{s.Installation},{data}::jsonb,{source})
                ON CONFLICT DO NOTHING
                """,ct);
        else
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.access_journal(tenant,branch,installation,controller,operation,kind,version,actor,body)
                VALUES({s.Tenant},{s.Branch},{s.Installation},{panel},{id},{kind},{version},{s.Installation},{data}::jsonb)
                ON CONFLICT DO NOTHING
                """,ct);
        if(!await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT FROM public.access_journal WHERE tenant={s.Tenant} AND branch={s.Branch}
              AND installation={s.Installation} AND controller={panel} AND operation={id} AND kind={kind}
              AND version={version} AND body={data}::jsonb) AS "Value"
            """).SingleAsync(ct)) throw new InvalidDataException();
    }

    private Task<long> PlanPosition(GymContext db,CancellationToken ct) =>
        db.Database.SqlQuery<long>($"""
            SELECT coalesce(max(source_revision),0) AS "Value" FROM public.access_journal
            WHERE tenant={scope.Tenant} AND branch={scope.Branch} AND installation={scope.Installation} AND kind='policy'
            """).SingleAsync(ct);

    private async Task<PanelObservation[]> PendingAccess(GymContext db,CancellationToken ct)
    {
        var rows=JournalRows(db,scope);
        return (await rows.Where(x=>x.Kind=="event" && !rows.Any(y=>y.Kind=="receipt" && y.Operation==x.Operation))
            .OrderBy(x=>x.Revision).Take(20).ToArrayAsync(ct)).Select(x=>Decode<PanelObservation>(x.Body)).ToArray();
    }

    private async Task<AccessPlan> CurrentPlan(GymContext db,Guid controller,CancellationToken ct)
    {
        await RequireDevice(db,controller,ct);
        var config=(await Catalog(db,ct)).Select(x=>x.Event.Input).Last(x=>
            x.Operation==controller && x.Kind=="register" || x.Device==controller && x.Kind=="edit").Configuration;
        if(config==null || !DeviceCatalog.Profiles.Any(x=>x.Vendor==config.Vendor &&
            x.Model==config.Model && x.SupportsPlanning(config.Protocol))) throw new LicenseDenied();
        var latest=await JournalRows(db,scope).Where(x=>x.Kind=="policy" && x.Device==controller)
            .OrderByDescending(x=>x.Revision).FirstOrDefaultAsync(ct) ?? throw new LicenseDenied();
        var plan=Decode<AccessPlan>(latest.Body);
        if(!plan.Valid(DeviceCatalog.Profiles.Single(x=>x.Vendor==config.Vendor && x.Model==config.Model)))
            throw new LicenseDenied();
        return plan;
    }

    internal Task<PermissionProgress> ReconcileSynthetic(Guid panel,int version,PermissionStep step,CancellationToken token) =>
        Local(async(db,ct)=>{
            var plan=await CurrentPlan(db,panel,ct);
            if(plan.Version!=version) throw new InvalidDataException();
            var last=await JournalRows(db,scope).Where(x=>x.Device==panel && x.Kind=="reconcile")
                .OrderByDescending(x=>x.Revision).FirstOrDefaultAsync(ct);
            var progress=last==null?new PermissionProgress(version):Decode<PermissionProgress>(last.Body);
            if(progress.Desired!=version) progress=new(version);
            var next=progress.Move(version,step);
            if(next!=progress) await Journal(db,scope,panel,Guid.NewGuid(),"reconcile",version,Encode(next),ct);
            return next;
        },token);

    internal Task<PanelObservation> CaptureSynthetic(PanelEvent item,CancellationToken token) =>
        Local((db,ct)=>CapturePanel(db,item,ct),token);

    internal Task<long> CatchUpPanel(Guid controller, SyntheticPanel source, CancellationToken token) =>
        Local(async (db,ct) => {
            await CurrentPlan(db,controller,ct);
            var latest = await db.Database.SqlQuery<string>($"""
                SELECT body::text AS "Value" FROM public.simulation_log
                WHERE tenant={scope.Tenant} AND branch={scope.Branch} AND installation={scope.Installation}
                AND device={controller} AND kind='health' AND body->>'stream'='access'
                ORDER BY revision DESC LIMIT 1
                """).FirstOrDefaultAsync(ct);
            var offset = latest == null ? 0 : Decode<ReadPosition>(latest).Offset;
            var page = source.Read(offset,100);
            foreach(var item in page)
            {
                if(item.Controller!=controller) throw new InvalidDataException();
                await CapturePanel(db,item,ct);
            }
            if(page.Count>0) await Append(db,scope,controller,Guid.NewGuid(),"health",
                Encode(new ReadPosition(offset+page.Count,clock.GetUtcNow(),"access")),ct);
            return offset+page.Count;
        },token);

    private async Task<PanelObservation> CapturePanel(GymContext db, PanelEvent item, CancellationToken ct)
    {
            var plan=await CurrentPlan(db,item.Controller,ct);
            var id=PanelId(item);
            var prior=await JournalRows(db,scope).SingleOrDefaultAsync(x=>x.Kind=="event" && x.Operation==id,ct);
            if(prior!=null)
            {
                var old=Decode<PanelObservation>(prior.Body);
                return old.Original==item?old:throw new InvalidDataException();
            }
            var entries=(await Catalog(db,ct)).Select(x=>x.Event.Input);
            var member=entries.SingleOrDefault(x=>x.Kind=="map" && x.Device==item.Controller && x.Code==item.User)?.Member;
            var zone=await db.Tenants.Select(x=>x.Details.TimeZoneId).SingleAsync(ct);
            var observation=PanelObservation.Normalize(new(scope.Tenant,scope.Branch,scope.Installation,item.Controller),
                plan,item,member,TimeZoneInfo.FindSystemTimeZoneById(zone),clock.GetUtcNow());
            await Journal(db,scope,item.Controller,id,"event",plan.Version,Encode(observation),ct);
            return observation;
    }

    private static async Task AcceptAccess(GymContext db,Binding s,PanelObservation input,CancellationToken ct)
    {
        if(!input.Synthetic || input.Original==null ||
            input.Scope!=new DeviceScope(s.Tenant,s.Branch,s.Installation,input.Original.Controller)) throw new AccessDenied();
        var panel=input.Scope.Device;
        var raw=await db.Database.SqlQuery<string>($"""
            SELECT body::text AS "Value" FROM public.access_journal WHERE tenant={s.Tenant} AND branch={s.Branch}
            AND installation={s.Installation} AND controller={panel} AND kind='policy' AND version={input.Version}
            """).SingleOrDefaultAsync(ct) ?? throw new AccessDenied();
        if(input.Member!=null && !await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT FROM public.device_activity WHERE tenant={s.Tenant} AND branch={s.Branch}
            AND installation={s.Installation} AND kind='map' AND device={panel} AND member={input.Member}
            AND code={input.Original.User}) AS "Value"
            """).SingleAsync(ct)) throw new AccessDenied();
        var zone=await db.Database.SqlQueryRaw<string>("""SELECT "Details_TimeZoneId" AS "Value" FROM public."Tenants" """).SingleAsync(ct);
        var verified=PanelObservation.Normalize(input.Scope,Decode<AccessPlan>(raw),input.Original,input.Member,
            TimeZoneInfo.FindSystemTimeZoneById(zone),input.Received);
        if(input!=verified) throw new AccessDenied();
        await Journal(db,s,panel,PanelId(input.Original),"event",input.Version,Encode(input),ct);
    }
}
