using Gymvoryn.Backup;

namespace Gymvoryn.Tests.Backup;

public sealed class StorageTests:IDisposable
{
    private readonly DirectoryInfo root=Directory.CreateTempSubdirectory("gym-test-");
    private readonly Fixture source=new();
    private readonly Vault keys=new();
    private LocalStore Store()=>new(root.FullName,source.Description.Owner);
    private BackupRunner Runner()=>new(Store(),keys,TimeProvider.System);
    public void Dispose()
    {
        foreach(var f in root.GetFiles("gym-*")) f.Delete();
        root.Delete();
    }

    [Fact]
    public void DestinationAndLockAreBound()
    {
        var owner=source.Description.Owner;
        Assert.Throws<InvalidDataException>(()=>new LocalStore(Path.Combine(root.FullName,".."),owner));
        Assert.Throws<InvalidDataException>(()=>new LocalStore(root.FullName,owner,Destination.Network));
        Assert.ThrowsAny<IOException>(()=>new LocalStore(Path.Combine(root.FullName,"absent"),owner,Destination.Removable));
        using var lease=Store().Acquire();
        Assert.Throws<IOException>(()=>Runner().Queue(Guid.NewGuid(),Purpose.Manual));
    }

    [Fact]
    public async Task RestartRetryCancellationAndPublication()
    {
        var first=Runner().Queue(Guid.NewGuid(),Purpose.Manual);
        Assert.Equal(first,Runner().Queue(first.Id,Purpose.Manual));
        var done=await Runner().Tick(source,default);
        Assert.Equal(Stage.Completed,done!.Stage);
        Assert.Null(await Runner().Tick(source,default));
        var file=Assert.Single(root.GetFiles("*.gyb"));
        Assert.Equal(file.Length,done.Bytes);
        source.Fail=true;
        Runner().Queue(Guid.NewGuid(),Purpose.Safety);
        Assert.Equal(Stage.Failed,(await Runner().Tick(source,default))!.Stage);
        Runner().Queue(Guid.NewGuid(),Purpose.PreUpgrade);
        Assert.Equal(Stage.Cancelled,(await Runner().Tick(source,new CancellationToken(true)))!.Stage);
        Assert.Empty(root.GetFiles("*.partial"));
        Assert.Single(root.GetFiles("*.gyb"));
        Assert.Equal(done.Bytes,(await Store().Verify(first.Id,source.Description.Owner,keys,default)).FileBytes);
        var state=Store().Read();
        state.Jobs.Add(new(Guid.NewGuid(),Purpose.Scheduled,Stage.Encrypting,DateTimeOffset.UtcNow));
        Store().Save(state);
        await Runner().Tick(source,default);
        Assert.Equal(Stage.Interrupted,Store().Read().Jobs.Last().Stage);
    }

    [Fact]
    public async Task RefuseLowSpaceAndCoalesceMissedIntervals()
    {
        var full=new LocalStore(root.FullName,source.Description.Owner,reserveBytes:long.MaxValue);
        await Assert.ThrowsAsync<StorageFullException>(()=>full.Publish(source.Request(),source,keys,_=>{},default));
        Store().Save(new(new(Hours:1,Enabled:true),DateTimeOffset.UtcNow.AddDays(-5)));
        Assert.Equal(Stage.Completed,(await Runner().Tick(source,default))!.Stage);
        Assert.Null(await Runner().Tick(source,default));
        Assert.Single(Store().Read().Jobs);
    }

    [Fact]
    public void LastGoodManualAndProtectedPointsSurvive()
    {
        var now=DateTimeOffset.UtcNow;
        var jobs=Enumerable.Range(0,8).Select(i=>new Job(Guid.NewGuid(),Purpose.Scheduled,Stage.Completed,now.AddDays(-i))).ToArray();
        jobs[3]=jobs[3] with {Protected=true};
        jobs[4]=jobs[4] with {Purpose=Purpose.Manual};
        jobs[5]=jobs[5] with {Stage=Stage.Failed};
        var policy=new BackupPolicy(Daily:0,Weekly:0,Monthly:0,Minimum:2);
        Assert.Empty(Retention.Expired([jobs[0]],policy));
        Assert.Equal(new[]{jobs[2],jobs[6],jobs[7]},Retention.Expired(jobs,policy));
        Assert.Empty(Retention.Expired(jobs,policy with {Daily=8}));
    }
}
