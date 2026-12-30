using System.Diagnostics;
using System.Security.Cryptography;

namespace Gymvoryn.Backup;

public sealed class BackupRunner(LocalStore store,IRecoveryKeys keys,TimeProvider clock)
{
    private DateTimeOffset Now=>clock.GetUtcNow();

    public Job Queue(Guid id,Purpose purpose)
    {
        if(id==Guid.Empty || !Enum.IsDefined(purpose) || purpose==Purpose.Scheduled) throw new InvalidDataException();
        using var lease=store.Acquire();
        var state=store.Read();
        var prior=state.Jobs.SingleOrDefault(j=>j.Id==id);
        if(prior!=null) return prior.Purpose==purpose?prior:throw new InvalidDataException();
        if(state.Jobs.Any(j=>j.Stage==Stage.Queued)) throw new InvalidOperationException();
        var job=new Job(id,purpose,Stage.Queued,Now,Protected:true);
        state.Jobs.Add(job);
        state.Notify(id,"queued",Now);
        store.Save(state);
        return job;
    }

    public void Configure(BackupPolicy policy,Guid operation)
    {
        using var lease=store.Acquire();
        var state=store.Read();
        policy.Validate();
        if(operation==Guid.Empty || policy.Destination!=store.Kind) throw new InvalidDataException();
        if(state.Events.Any(e=>e.Id==operation && e.Code=="configured")) return;
        state.Notify(operation,"configured",Now);
        store.Save(state with {Policy=policy,Next=policy.Enabled?policy.Next(Now):null,Attempts=0});
    }

    public async Task<Job?> Tick(IBackupSource source,CancellationToken ct)
    {
        using var lease=store.Acquire();
        var state=store.Read();
        var now=Now;
        foreach(var j in state.Jobs.Where(x=>x.Stage is >=Stage.Running and <=Stage.Publishing).ToArray())
        {
            var interrupted=j.Move(Stage.Interrupted,now,"restart");
            if(j.Stage==Stage.Publishing)
            {
                try
                {
                    var verified=await store.Verify(j.Id,source.Description.Owner,keys,ct);
                    interrupted=j.Move(Stage.Completed,verified.Completed) with {Bytes=verified.FileBytes};
                }
                catch(Exception e) when(e is IOException or CryptographicException or InvalidDataException) {}
            }
            state.Jobs[state.Jobs.IndexOf(j)]=interrupted;
            state.Notify(j.Id,interrupted.Stage==Stage.Completed?"completed":"interrupted",now);
            if(j.Purpose==Purpose.Scheduled) state=state.Finish(now,interrupted.Stage==Stage.Completed);
            store.Save(state);
        }
        if(state.Policy.Enabled && state.Overdue(now))
        {
            var last=state.Jobs.LastOrDefault(j=>j.Stage==Stage.Completed)?.Id??Guid.Empty;
            var count=state.Events.Count;
            state.Notify(last,"overdue",now);
            if(count!=state.Events.Count) store.Save(state);
        }
        var job=state.Jobs.FirstOrDefault(j=>j.Stage==Stage.Queued);
        if(job==null)
        {
            if(!state.Policy.Enabled || state.Next==null || state.Next>now) return null;
            job=new Job(Guid.NewGuid(),Purpose.Scheduled,Stage.Scheduled,now).Move(Stage.Queued,now);
            state.Jobs.Add(job);
            store.Save(state);
        }
        int index=state.Jobs.IndexOf(job);
        var timer=Stopwatch.StartNew();
        void Move(Stage next)
        {
            job=job.Move(next,Now);
            state.Jobs[index]=job;
            store.Save(state);
        }
        Move(Stage.Running);
        try
        {
            var request=new Request(job.Id,job.Purpose,source.Description,Now);
            var result=await store.Publish(request,source,keys,Move,ct);
            job=job.Move(Stage.Completed,Now,"integrity_verified") with {Bytes=result.FileBytes};
        }
        catch(Exception e)
        {
            var reason=e switch
            {
                OperationCanceledException=>"cancelled",StorageFullException=>"storage_full",
                CryptographicException=>"key_or_integrity",InvalidDataException=>"invalid_backup",
                IOException or UnauthorizedAccessException=>"storage_or_source_unavailable",_=>"provider_failed"
            };
            job=job.Move(e is OperationCanceledException?Stage.Cancelled:Stage.Failed,Now,reason);
        }
        state.Jobs[index]=job=job with {DurationMs=timer.ElapsedMilliseconds};
        state.Notify(job.Id,job.Stage==Stage.Completed?"completed":job.Code!,Now);
        if(job.Purpose==Purpose.Scheduled) state=state.Finish(Now,job.Stage==Stage.Completed);
        store.Save(state);
        return job;
    }
}
