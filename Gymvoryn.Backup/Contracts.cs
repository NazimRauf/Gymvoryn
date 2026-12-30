namespace Gymvoryn.Backup;

public enum Boundary { Platform, Branch, Installation }
public enum Purpose { Manual, Scheduled, PreUpgrade, Safety, RecoveryExport }
public enum Destination { Local, Removable, Network, Offsite }
public enum Stage { Scheduled, Queued, Running, Encrypting, Verifying, Publishing, Completed, Failed, Cancelled, Interrupted, RestoreTested }
public sealed record Owner(Boundary Boundary,Guid Tenant,Guid Branch,Guid Installation)
{
    public bool Valid => Boundary switch
    {
        Boundary.Platform => Tenant==Guid.Empty && Branch==Guid.Empty && Installation==Guid.Empty,
        Boundary.Branch => Tenant!=Guid.Empty && Branch!=Guid.Empty && Installation==Guid.Empty,
        Boundary.Installation => Tenant!=Guid.Empty && Branch!=Guid.Empty && Installation!=Guid.Empty,
        _ => false
    };
}
public sealed record BackupPolicy(string Zone="Asia/Karachi",int Hours=24,int Minute=120,int Weekday=1,
    int RetryMinutes=15,int Retries=3,int Daily=7,int Weekly=4,int Monthly=12,int Minimum=2,
    int LocalRpoHours=1,int OffsiteRpoHours=24,int RtoHours=4,int MaxUsagePercent=90,
    Destination Destination=Destination.Local,bool Enabled=false)
{
    public TimeZoneInfo Validate()
    {
        if(string.IsNullOrWhiteSpace(Zone) || Zone.Length>100 || Hours is not (1 or 6 or 24 or 168) ||
            Minute is <0 or >=1440 || Weekday is <0 or >6 || RetryMinutes is <1 or >1440 || Retries is <0 or >10 ||
            Daily is <0 or >366 || Weekly is <0 or >260 || Monthly is <0 or >120 || Minimum is <1 or >100 ||
            MaxUsagePercent is <1 or >99 || !Enum.IsDefined(Destination) ||
            new[]{LocalRpoHours,OffsiteRpoHours,RtoHours}.Any(h=>h is <1 or >8760)) throw new InvalidDataException();
        try { return TimeZoneInfo.FindSystemTimeZoneById(Zone); }
        catch(Exception e) when(e is TimeZoneNotFoundException or InvalidTimeZoneException){throw new InvalidDataException();}
    }

    // Wall-clock slots. Skip nonexistent times and choose one occurrence during fall-back.
    public DateTimeOffset Next(DateTimeOffset after)
    {
        var zone=Validate();
        var day=TimeZoneInfo.ConvertTime(after,zone).Date;
        for(int d=0;d<=15;d++)
        {
            var date=day.AddDays(d);
            if(Hours==168 && (int)date.DayOfWeek!=Weekday) continue;
            for(int m=Minute%(Hours*60);m<1440;m+=Hours*60)
            {
                var wall=date.AddMinutes(m);
                if(zone.IsInvalidTime(wall)) continue;
                DateTimeOffset instant=TimeZoneInfo.ConvertTimeToUtc(wall,zone);
                if(instant>after) return instant;
            }
        }
        throw new InvalidDataException();
    }
}
public sealed record Snapshot(Owner Owner,string App,string Schema,int PgMajor,string Format,string[] Categories,string[] Extensions);
public sealed record Request(Guid Id,Purpose Purpose,Snapshot Source,DateTimeOffset Created);
public sealed record Manifest(int Version,Request Request,DateTimeOffset Completed,Guid KeyId,string Cipher,
    long PlainBytes,long FileBytes,string Sha256,string Status);
public interface IBackupSource
{
    Snapshot Description {get;}
    Task WriteTo(Stream destination,CancellationToken token);
}
public interface IRecoveryKeys
{
    Guid Active {get;}
    // Return an owned copy from a separate vault. Caller clears the copy.
    byte[] Open(Guid id);
}
public interface IBackupStorage
{
    Destination Kind {get;}
    Task<Manifest> Publish(Request request,IBackupSource source,IRecoveryKeys keys,Action<Stage> progress,CancellationToken ct);
    Task<Manifest> Verify(Guid id,Owner owner,IRecoveryKeys keys,CancellationToken ct);
}
public sealed record Job(Guid Id,Purpose Purpose,Stage Stage,DateTimeOffset At,string? Code=null,
    long Bytes=0,long DurationMs=0,bool Protected=false)
{
    public Job Move(Stage next,DateTimeOffset at,string? code=null)
    {
        var valid=(Stage,next) switch
        {
            (Stage.Scheduled,Stage.Queued) or (Stage.Queued,Stage.Running) or (Stage.Running,Stage.Encrypting)
                or (Stage.Encrypting,Stage.Verifying) or (Stage.Verifying,Stage.Publishing)
                or (Stage.Publishing,Stage.Completed) => true,
            (>=Stage.Queued and <=Stage.Publishing,Stage.Failed or Stage.Cancelled or Stage.Interrupted)=>true,
            _=>false
        };
        return valid ? this with {Stage=next,At=at,Code=code}:throw new InvalidOperationException();
    }
}
public sealed record BackupEvent(Guid Id,string Code,DateTimeOffset At);
public interface IBackupCatalog
{
    Catalog Read();
    void Save(Catalog state);
}
public sealed record Catalog(BackupPolicy Policy,DateTimeOffset? Next=null,int Attempts=0)
{
    public List<Job> Jobs {get;init;}=[];
    public List<BackupEvent> Events {get;init;}=[];
    public void Notify(Guid id,string code,DateTimeOffset now)
    {
        if(Events.Any(e=>e.Id==id && e.Code==code)) return;
        Events.Add(new(id,code,now));
    }
    public bool Overdue(DateTimeOffset now) => !Jobs.Any(j=>j.Stage is Stage.Completed or Stage.RestoreTested &&
        j.Code!="integrity_failure" && j.At<=now && now-j.At<=TimeSpan.FromHours(Policy.LocalRpoHours));
    public Catalog Finish(DateTimeOffset now,bool success) =>
        !success && Attempts<Policy.Retries ? this with {Next=now.AddMinutes(Policy.RetryMinutes),Attempts=Attempts+1} :
            this with {Next=Policy.Enabled?Policy.Next(now):null,Attempts=0};
}
