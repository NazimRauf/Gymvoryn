using System.Text.Json;

namespace Gymvoryn.Backup;

public sealed class StorageFullException():IOException("Backup capacity unavailable.");
public sealed class LocalStore : IBackupStorage,IBackupCatalog
{
    private readonly DirectoryInfo root;
    private readonly Owner owner;
    private readonly string prefix;
    private readonly long reserve;
    public Destination Kind {get;}
    public LocalStore(string approvedDirectory,Owner owner,Destination kind=Destination.Local,long reserveBytes=64*1024*1024)
    {
        if(!owner.Valid || reserveBytes<0 || kind is not (Destination.Local or Destination.Removable) ||
            !Path.IsPathFullyQualified(approvedDirectory) || approvedDirectory.StartsWith(@"\\") ||
            approvedDirectory.StartsWith("//") || approvedDirectory.Split('/','\\').Any(x=>x is "." or "..") ||
            OperatingSystem.IsWindows() && approvedDirectory[2..].Contains(':')) throw new InvalidDataException();
        root=new DirectoryInfo(approvedDirectory);
        if(root.Parent==null) throw new InvalidDataException();
        this.owner=owner;
        Kind=kind;
        reserve=reserveBytes;
        prefix=$"gym-{owner.Boundary}-{owner.Tenant:N}-{owner.Branch:N}-{owner.Installation:N}-";
        CheckRoot();
    }
    private DriveInfo CheckRoot()
    {
        var drive=new DriveInfo(root.Root.FullName);
        if(drive.DriveType==DriveType.Network || !drive.IsReady ||
            Kind==Destination.Removable && drive.DriveType!=DriveType.Removable) throw new IOException("Destination unavailable.");
        for(var dir=root;dir!=null;dir=dir.Parent)
        {
            dir.Refresh();
            if(!dir.Exists) throw new DirectoryNotFoundException();
            if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
        }
        return drive;
    }
    private string FileName(string suffix)
    {
        CheckRoot();
        var path=Path.Combine(root.FullName,prefix+suffix);
        var info=new FileInfo(path);
        if(info.LinkTarget!=null || info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException();
        return path;
    }
    private string Artifact(Guid id)=>FileName(id.ToString("N")+".gyb");
    public IDisposable Acquire()=>new FileStream(FileName("job.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    public Catalog Read()
    {
        var file=FileName("catalog.json");
        if(!File.Exists(file)) return new(new BackupPolicy(Destination:Kind));
        using var stream=File.OpenRead(file);
        if(stream.Length>16*1024*1024) throw new InvalidDataException();
        var state=JsonSerializer.Deserialize<Catalog>(stream)??throw new InvalidDataException();
        state.Policy.Validate();
        if(state.Policy.Destination!=Kind) throw new InvalidDataException();
        return state;
    }
    public void Save(Catalog state)
    {
        state.Policy.Validate();
        if(state.Policy.Destination!=Kind) throw new InvalidDataException();
        var temp=FileName(Guid.NewGuid().ToString("N")+".pending");
        using var stage=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        try
        {
            JsonSerializer.Serialize(stage,state);
            if(stage.Length>16*1024*1024) throw new InvalidDataException();
            stage.Flush(true);
            stage.Close();
            File.Move(temp,FileName("catalog.json"),true);
        }
        finally { stage.Dispose(); File.Delete(temp); }
    }
    private void Space(int maxPercent)
    {
        var drive=CheckRoot();
        if(drive.AvailableFreeSpace<reserve || drive.AvailableFreeSpace<drive.TotalSize*(1-maxPercent/100d))
            throw new StorageFullException();
    }
    public async Task<Manifest> Publish(Request request,IBackupSource source,IRecoveryKeys keys,Action<Stage> progress,CancellationToken ct)
    {
        if(request.Source.Owner!=owner) throw new UnauthorizedAccessException();
        var policy=Read().Policy;
        Space(policy.MaxUsagePercent);
        var temp=FileName(Guid.NewGuid().ToString("N")+".partial");
        using var stage=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);
        try
        {
            progress(Stage.Encrypting);
            await Envelope.Seal(stage,request,source,keys,ct);
            stage.Flush(true);
            Space(policy.MaxUsagePercent);
            progress(Stage.Verifying);
            var manifest=Envelope.Verify(stage,request.Id,owner,keys,ct);
            stage.Close();
            progress(Stage.Publishing);
            ct.ThrowIfCancellationRequested();
            File.Move(temp,Artifact(request.Id),false);
            return manifest;
        }
        finally { stage.Dispose(); File.Delete(temp); }
    }
    internal FileStream Open(Guid id)=>new(Artifact(id),FileMode.Open,FileAccess.Read,FileShare.None);
    public Task<Manifest> Verify(Guid id,Owner expected,IRecoveryKeys keys,CancellationToken ct)
    {
        if(expected!=owner) throw new UnauthorizedAccessException();
        using var file=Open(id);
        return Task.FromResult(Envelope.Verify(file,id,owner,keys,ct));
    }
    public async Task<int> Retain(IRecoveryKeys keys,CancellationToken ct)
    {
        using var lease=Acquire();
        var state=Read();
        var candidates=state.Jobs.Where(j=>j.Stage is Stage.Completed or Stage.RestoreTested).ToArray();
        // Abort pruning if any recovery point is missing, unreadable or belongs to another scope.
        foreach(var j in candidates) await Verify(j.Id,owner,keys,ct);
        var expired=Retention.Expired(candidates,state.Policy);
        foreach(var job in expired)
        {
            ct.ThrowIfCancellationRequested();
            state.Notify(job.Id,"retention_selected",DateTimeOffset.UtcNow);
            Save(state);
            File.Delete(Artifact(job.Id));
            state.Jobs.Remove(job);
            state.Notify(job.Id,"retention_completed",DateTimeOffset.UtcNow);
            Save(state);
        }
        return expired.Length;
    }
}

public static class Retention
{
    public static Job[] Expired(IEnumerable<Job> jobs,BackupPolicy policy)
    {
        var zone=policy.Validate();
        var ordered=jobs.Where(j=>j.Stage is Stage.Completed or Stage.RestoreTested)
            .DistinctBy(j=>j.Id).OrderByDescending(j=>j.At).ToArray();
        var keep=ordered.Take(policy.Minimum).Select(j=>j.Id).ToHashSet();
        DateTime Day(Job j)=>TimeZoneInfo.ConvertTime(j.At,zone).Date;
        void Preserve(Func<DateTime,DateTime> bucket,int count)=>
            keep.UnionWith(ordered.DistinctBy(j=>bucket(Day(j))).Take(count).Select(j=>j.Id));
        Preserve(d=>d,policy.Daily);
        Preserve(d=>d.AddDays(-((int)d.DayOfWeek+6)%7),policy.Weekly);
        Preserve(d=>new DateTime(d.Year,d.Month,1),policy.Monthly);
        return ordered.Where(j=>!keep.Contains(j.Id) && !j.Protected && j.Stage!=Stage.RestoreTested &&
            j.Purpose is Purpose.Scheduled && j.At<ordered[0].At).ToArray();
    }
}
