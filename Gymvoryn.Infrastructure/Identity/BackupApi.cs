using Gymvoryn.Backup;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Owner=Gymvoryn.Backup.Owner;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record BackupBinding(Owner Owner,IConfigurationSection Settings)
{
    public LocalStore Store()=>new(Settings["Directory"]??throw new InvalidDataException(),Owner,
        Settings.GetValue<bool>("Removable")?Destination.Removable:Destination.Local);
    public IRecoveryKeys Keys()
    {
        var pin=Settings["CertificateSha256"];
        if(pin is not {Length:64} || !Guid.TryParse(Settings["ActiveKey"],out var active)) throw new CryptographicException();
        var wraps=Settings.GetSection("WrappedKeys").GetChildren().ToDictionary(x=>Guid.Parse(x.Key),
            x=>Convert.FromBase64String(x.Value??""));
        if(!wraps.ContainsKey(active)) throw new CryptographicException();
        return new WrappedKeyRing(active,wraps,()=>{
            using var store=new X509Store(StoreName.My,StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly|OpenFlags.OpenExistingOnly);
            foreach(var cert in store.Certificates)
            {
                using(cert)
                    if(cert.GetCertHashString(HashAlgorithmName.SHA256)==pin && cert.HasPrivateKey)
                        return cert.GetRSAPrivateKey()??throw new CryptographicException();
            }
            throw new CryptographicException();
        });
    }
}

internal sealed class BackupRegistry(IConfiguration config)
{
    internal BackupBinding[] All {get;}=config.GetSection("Backup:Branches").GetChildren()
        .Select(s=>new BackupBinding(new(Boundary.Branch,s.GetValue<Guid>("Tenant"),s.GetValue<Guid>("Branch"),Guid.Empty),s))
        .Where(b=>b.Owner.Valid).ToArray();
    internal BackupBinding? Find(Guid tenant,Guid branch)=>All.SingleOrDefault(b=>b.Owner.Tenant==tenant && b.Owner.Branch==branch);
}

internal sealed class BranchExport(IdentityStore store,Owner owner):IBackupSource
{
    internal static Gymvoryn.Backup.Snapshot Describe(Owner scope)=>new(scope,typeof(BranchExport).Assembly.GetName().Version!.ToString(),
        "20270108010001_CloudBranchTimeZones",18,"branch-jsonl-v1",
        ["branch_configuration","members","member_events","membership_events","member_finance","device_activity","access_journal","access_settings","observations"],[]);
    public Gymvoryn.Backup.Snapshot Description {get;}=Describe(owner);
    public Task WriteTo(Stream destination,CancellationToken token)=>store.Run(owner.Tenant,Guid.NewGuid(),async w=>{
        var branch=owner.Branch;
        if(owner.Boundary!=Boundary.Branch || !owner.Valid || !await w.ActiveTenant() ||
            !(await w.Branches()).Contains(branch)) throw new AccessDenied();
        var now=DateTimeOffset.UtcNow;
        var policy=LicenseApi.Policy(await LicenseApi.Load(w,w.Scope));
        var account=(await CommercialApi.Read(w,w.Scope,DateOnly.FromDateTime(now.UtcDateTime))).Single();
        if(policy?.Features.Contains("backup")!=true || account.Entitlement?.Plan.Features.Contains("backup")!=true)
            throw new AccessDenied();
        if(await w.Db.Database.SqlQueryRaw<int>("""SELECT current_setting('server_version_num')::int/10000 AS "Value" """)
            .SingleAsync(token)!=17 || (await w.Db.Database.GetAppliedMigrationsAsync(token)).LastOrDefault()!=Description.Schema)
            throw new InvalidDataException();
        // One statement snapshot. No account secrets, attachments, license records or device secret rows.
        var rows=w.Db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_object('category',category,'record',record_data)::text AS "Value" FROM (
                SELECT 'branch_configuration' category,jsonb_build_object('id',b."Id",'code',b."Code",'name',b."Name",
                    'address',b."Address",'status',b."Status",'timeZoneId',b.time_zone_id) record_data
                    FROM public."Branches" b WHERE b."TenantId"={w.Scope} AND b."Id"={branch}
                UNION ALL
                SELECT 'members' category,to_jsonb(m) record_data FROM public.members m WHERE tenant={w.Scope} AND branch={branch}
                UNION ALL SELECT 'member_events',to_jsonb(m) FROM public.member_events m WHERE tenant={w.Scope} AND branch={branch}
                UNION ALL SELECT 'membership_events',to_jsonb(m) FROM public.membership_events m WHERE tenant={w.Scope} AND branch={branch}
                UNION ALL SELECT 'member_finance',to_jsonb(m) FROM public.member_finance m WHERE tenant={w.Scope} AND branch={branch}
                UNION ALL SELECT 'device_activity',to_jsonb(m) FROM public.device_activity m WHERE tenant={w.Scope} AND branch={branch}
                UNION ALL SELECT 'access_journal',to_jsonb(m) FROM public.access_journal m WHERE tenant={w.Scope} AND branch={branch}
                UNION ALL SELECT 'access_settings',to_jsonb(m) FROM public.access_settings m WHERE tenant={w.Scope} AND branch={branch}
                UNION ALL SELECT 'observations',to_jsonb(m) FROM public.simulation_log m WHERE tenant={w.Scope} AND branch={branch}
                  AND kind IN ('scan','result')
            ) export_rows
            """);
        await using var writer=new StreamWriter(destination,new UTF8Encoding(false,true),16384,true);
        await writer.WriteLineAsync("{\"format\":\"branch-jsonl-v1\"}");
        await foreach(var row in rows.AsAsyncEnumerable().WithCancellation(token))
        {
            if(row.Length>1024*1024) throw new InvalidDataException();
            await writer.WriteLineAsync(row.AsMemory(),token);
        }
        await writer.FlushAsync(token);
        return true;
    },token);
}

internal sealed class BackupWorker(BackupRegistry registry,IServiceScopeFactory services,TimeProvider clock,
    ILogger<BackupWorker> logger,IConfiguration config):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        var failed=new System.Collections.Concurrent.ConcurrentDictionary<Owner,bool>();
        var limit=Math.Clamp(config.GetValue("Backup:Concurrency",1),1,4);
        while(!token.IsCancellationRequested)
        {
            await Parallel.ForEachAsync(registry.All,new ParallelOptions{CancellationToken=token,MaxDegreeOfParallelism=limit},
                async(binding,ct)=>{
                    try
                    {
                        using var scope=services.CreateScope();
                        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
                        deadline.CancelAfter(TimeSpan.FromMinutes(30));
                        var database=scope.ServiceProvider.GetRequiredService<IdentityStore>();
                        var storage=binding.Store();
                        var keys=binding.Keys();
                        var job=await new BackupRunner(storage,keys,clock).Tick(new BranchExport(database,binding.Owner),deadline.Token);
                        if(job?.Stage==Stage.Completed && binding.Settings.GetValue<bool>("ApplyRetention"))
                            await storage.Retain(keys,deadline.Token);
                        failed.TryRemove(binding.Owner,out _);
                    }
                    catch(OperationCanceledException) when(ct.IsCancellationRequested) {}
                    catch(Exception) { if(failed.TryAdd(binding.Owner,true)) logger.LogWarning("Backup scan unavailable. Check storage, license and recovery key configuration."); }
                });
            await Task.Delay(TimeSpan.FromMinutes(1),token);
        }
    }
}

internal sealed record BackupAction(Guid Branch,Guid Operation,string Action,Guid? Id=null,BackupPolicy? Policy=null);
internal static partial class MemberApi
{
    private static void MapBackups(WebApplication app)
    {
        var root=app.MapGroup("/api/v1/gym/backup").WithMetadata(new Realm(false)).RequireAuthorization("backup.view");
        root.MapGet("",(Guid branch,IdentityStore store,RequestIdentity user,TimeProvider clock,BackupRegistry registry,CancellationToken ct)=>
            Run<object>(store,user,clock,false,(w,p,allowed)=>{
                if(!allowed.Contains(branch) || p.Role!="GymOwner") throw new AccessDenied();
                var binding=registry.Find(w.Scope,branch);
                if(binding==null) return Task.FromResult<object>(new {configured=false,reason="destination_unconfigured"});
                try
                {
                    var state=binding.Store().Read();
                    var keyRing=binding.Keys();
                    CryptographicOperations.ZeroMemory(keyRing.Open(keyRing.Active));
                    var recent=state.Jobs.OrderByDescending(j=>j.At).Take(50)
                        .Select(j=>new {j.Id,j.At,j.Code,j.DurationMs,j.Bytes,stage=j.Stage.ToString(),purpose=j.Purpose.ToString()});
                    return Task.FromResult<object>(new {configured=true,state.Policy,state.Next,history=recent,
                        overdue=state.Overdue(clock.GetUtcNow()),bytes=state.Jobs.Sum(j=>j.Bytes),
                        last=state.Jobs.LastOrDefault(j=>j.Stage==Stage.Completed && j.Code!="integrity_failure")?.At,
                        verified=state.Events.LastOrDefault(e=>e.Code is "integrity_verified" or "completed")?.At,
                        alerts=state.Events.TakeLast(10).Select(e=>new {e.Code,e.At})});
                }
                catch(Exception e) when(e is IOException or InvalidDataException or CryptographicException or FormatException or UnauthorizedAccessException)
                {return Task.FromResult<object>(new {configured=false,reason="storage_or_key_unavailable"});}
            },ct,"backup"));
        root.MapPost("",(BackupAction input,IdentityStore store,RequestIdentity user,TimeProvider clock,BackupRegistry registry,CancellationToken ct)=>
            Run<object>(store,user,clock,true,async(w,p,allowed)=>{
                var permission=input.Action switch {"configure"=>"backup.configure","create" or "verify"=>"backup.create",
                    "plan"=>"restore.approve",_=>throw new InvalidInput()};
                if(!allowed.Contains(input.Branch) || p.Role!="GymOwner" || !p.Permissions.Contains(permission))
                    throw new AccessDenied();
                if(input.Operation==Guid.Empty) throw new InvalidInput();
                var binding=registry.Find(w.Scope,input.Branch)??throw new InvalidInput();
                var storage=binding.Store();
                var keys=binding.Keys();
                var runner=new BackupRunner(storage,keys,clock);
                w.Record("backup."+input.Action,input.Operation);
                if(input.Action=="create") return runner.Queue(input.Operation,Purpose.RecoveryExport).Id;
                if(input.Action=="configure")
                {
                    try { runner.Configure(input.Policy??throw new InvalidInput(),input.Operation); }
                    catch(InvalidDataException){throw new InvalidInput();}
                    return input.Operation;
                }
                using var lease=storage.Acquire();
                var state=storage.Read();
                if(input.Id is not Guid id || !state.Jobs.Any(j=>j.Id==id && j.Stage==Stage.Completed)) throw new InvalidInput();
                try
                {
                    var manifest=await storage.Verify(id,binding.Owner,keys,ct);
                    long? records=input.Action=="plan"?storage.InspectBranch(manifest,BranchExport.Describe(binding.Owner),keys,ct):null;
                    var index=state.Jobs.FindIndex(j=>j.Id==id);
                    state.Jobs[index]=state.Jobs[index] with {Code="integrity_verified"};
                    state.Notify(input.Operation,"integrity_verified",clock.GetUtcNow());
                    if(input.Action=="plan") state.Notify(input.Operation,"restore_requested",clock.GetUtcNow());
                    storage.Save(state);
                    var plan=RecoveryPlan.Evaluate(manifest,new(Guid.Empty,BranchExport.Describe(binding.Owner),0,false,false,true,false));
                    return new {verified=true,records,plan.RequiredBytes,plan.Blockers,plan.CutoverAllowed};
                }
                catch(Exception e) when(e is IOException or CryptographicException or InvalidDataException or System.Text.Json.JsonException)
                {
                    var index=state.Jobs.FindIndex(j=>j.Id==id);
                    state.Jobs[index]=state.Jobs[index] with {Code="integrity_failure"};
                    state.Notify(id,"integrity_failure",clock.GetUtcNow());
                    if(input.Action=="plan") state.Notify(input.Operation,"restore_rejected",clock.GetUtcNow());
                    storage.Save(state);
                    return new {verified=false};
                }
            },ct,"backup"));

        app.MapGet("/api/v1/platform/tenants/{tenant:guid}/backup",(Guid tenant,RequestIdentity user,
            IdentityStore store,BackupRegistry registry,TimeProvider clock,CancellationToken ct)=>{
            if(tenant==Guid.Empty || user.Principal is not {TenantId:null,Role:"SuperAdmin"}) throw new AccessDenied();
            return store.Run(tenant,user.OperationId,async w=>{
                var branches=await w.Branches();
                var states=new List<Catalog>();
                foreach(var branch in branches)
                {
                    try
                    {
                        var binding=registry.Find(tenant,branch);
                        if(binding!=null) states.Add(binding.Store().Read());
                    }
                    catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException) {}
                }
                return new {branches=branches.Length,reported=states.Count,
                    overdue=states.Count(s=>s.Overdue(clock.GetUtcNow())),
                    failed=states.Sum(s=>s.Jobs.Count(j=>j.Stage==Stage.Failed || j.Code=="integrity_failure")),
                    last=states.SelectMany(s=>s.Jobs).Where(j=>j.Stage==Stage.Completed && j.Code!="integrity_failure").Max(j=>(DateTimeOffset?)j.At)};
            },ct);
        }).WithMetadata(new Realm(true)).RequireAuthorization("tenants.configure");
    }
}
