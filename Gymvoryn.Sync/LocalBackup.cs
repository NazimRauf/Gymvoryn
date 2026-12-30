using System.Runtime.Versioning;
using System.Text;
using Gymvoryn.Backup;
using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Licensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;

namespace Gymvoryn.Sync;

[SupportedOSPlatform("windows")]
internal sealed class LocalBackup(IConfiguration config,OfflineLicenses licenses,ILogger<DevicePump> pumpLog,
    ILogger<LocalBackup> log):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var pump=new DevicePump(config,licenses,pumpLog);
        var section=config.GetSection("Backup:Local");
        var failed=false;
        while(!ct.IsCancellationRequested)
        {
            try
            {
                using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct);
                stop.CancelAfter(TimeSpan.FromMinutes(30));
                // Reuse the bound key and lease checks only. No cloud poll or device request.
                await pump.WithExchange(async (_,connection,binding,_,identity)=>{
                    var owner=new Owner(Boundary.Installation,binding.Tenant,binding.Branch,binding.Installation);
                    if(section.GetValue<Guid>("Installation")!=owner.Installation || section.GetValue<Guid>("Tenant")!=owner.Tenant ||
                        section.GetValue<Guid>("Branch")!=owner.Branch) throw new LicenseDenied();
                    var settings=new BackupBinding(owner,section);
                    var storage=settings.Store();
                    var keys=settings.Keys();
                    var runner=new BackupRunner(storage,keys,TimeProvider.System);
                    if(storage.Read().Next==null && !storage.Read().Events.Any(e=>e.Code=="configured"))
                        runner.Configure(new BackupPolicy(section["Zone"]??"Asia/Karachi",section.GetValue("Hours",1),
                            section.GetValue("Minute",0),section.GetValue("Weekday",1),Destination:storage.Kind,Enabled:true),Guid.NewGuid());
                    var job=await runner.Tick(new InstallationExport(connection,binding,identity,licenses),stop.Token);
                    if(job?.Stage==Stage.Completed && section.GetValue<bool>("ApplyRetention"))
                        await storage.Retain(keys,stop.Token);
                },stop.Token);
                failed=false;
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested) {return;}
            catch(Exception)
            {
                if(!failed) log.LogWarning("Installation backup unavailable. Check activation, license, key custody and destination.");
                failed=true;
            }
            await Task.Delay(TimeSpan.FromMinutes(1),ct);
        }
    }
}

internal sealed class InstallationExport(string connection,Binding scope,LicenseScope identity,OfflineLicenses licenses):IBackupSource
{
    public Gymvoryn.Backup.Snapshot Description {get;}=new(new(Boundary.Installation,scope.Tenant,scope.Branch,scope.Installation),
        typeof(InstallationExport).Assembly.GetName().Version!.ToString(),"20270105010002_LocalAccessJournal",17,"installation-jsonl-v1",
        ["members","member_events","membership_events","member_finance","member_queue","device_activity","device_journal",
            "access_journal","outbox","inbox","checkpoints"],[]);

    public async Task WriteTo(Stream destination,CancellationToken token)
    {
        var grant=await licenses.Check(connection,identity,token)??throw new LicenseDenied();
        var now=DateTimeOffset.UtcNow;
        if(!grant.Allows("backup",now) || now>=grant.Expires || grant.Scope!=identity) throw new LicenseDenied();
        var t=scope.Tenant;
        var b=scope.Branch;
        var i=scope.Installation;
        await Protocol.Run(connection,scope,true,async(db,ct)=>{
            if(!await db.Installations.AnyAsync(x=>x.Id==i && x.BranchId==b && x.Version==scope.Generation &&
                (int)x.Status==1,ct)) throw new LicenseDenied();
            if(await db.Database.SqlQueryRaw<int>("""SELECT current_setting('server_version_num')::int/10000 AS "Value" """)
                .SingleAsync(ct)!=17 || (await db.Database.GetAppliedMigrationsAsync(ct)).LastOrDefault()!=Description.Schema)
                throw new InvalidDataException();
            var rows=db.Database.SqlQuery<string>($"""
                SELECT jsonb_build_object('category',category,'record',record_data)::text AS "Value" FROM (
                    SELECT 'members' category,to_jsonb(m) record_data FROM public.members m WHERE tenant={t} AND branch={b}
                    UNION ALL SELECT 'member_events',to_jsonb(m) FROM public.member_events m WHERE tenant={t} AND branch={b}
                    UNION ALL SELECT 'membership_events',to_jsonb(m) FROM public.membership_events m WHERE tenant={t} AND branch={b}
                    UNION ALL SELECT 'member_finance',to_jsonb(m) FROM public.member_finance m WHERE tenant={t} AND branch={b}
                    UNION ALL SELECT 'member_queue',jsonb_build_object('position',m.position,'state',m.state-'grant')
                        FROM public.member_devices m WHERE tenant={t} AND branch={b} AND installation={i}
                    UNION ALL SELECT 'device_activity',to_jsonb(m) FROM public.device_activity m
                        WHERE tenant={t} AND branch={b} AND (installation={i} OR installation IS NULL)
                    UNION ALL SELECT 'device_journal',to_jsonb(m) FROM public.simulation_log m
                        WHERE tenant={t} AND branch={b} AND installation={i}
                        AND (kind IN ('scan','ack','replica','result','cancel') OR kind='health' AND body ? 'offset')
                    UNION ALL SELECT 'access_journal',to_jsonb(m) FROM public.access_journal m
                        WHERE tenant={t} AND branch={b} AND installation={i}
                    UNION ALL SELECT 'outbox',to_jsonb(m) FROM public."Outbox" m
                        WHERE "TenantId"={t} AND "OriginInstallationId"={i} AND "EntityId"={b}
                    UNION ALL SELECT 'inbox',to_jsonb(m) FROM public."Inbox" m WHERE "TenantId"={t} AND "EntityId"={b}
                    UNION ALL SELECT 'checkpoints',to_jsonb(m)-'cursor_token'-'profile'-'command'
                        FROM public."Checkpoints" m WHERE "TenantId"={t} AND "InstallationId"={i}
                ) export_rows
                """);
            await using var writer=new StreamWriter(destination,new UTF8Encoding(false,true),16384,true);
            await writer.WriteLineAsync("{\"format\":\"installation-jsonl-v1\"}");
            await foreach(var row in rows.AsAsyncEnumerable().WithCancellation(ct))
            {
                if(row.Length>1024*1024) throw new InvalidDataException();
                await writer.WriteLineAsync(row.AsMemory(),ct);
            }
            await writer.FlushAsync(ct);
            return true;
        },token);
    }
}
