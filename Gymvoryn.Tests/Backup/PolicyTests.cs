using Gymvoryn.Backup;

namespace Gymvoryn.Tests.Backup;

public class PolicyTests
{
    [Theory]
    [InlineData(1,1)]
    [InlineData(6,6)]
    [InlineData(24,24)]
    [InlineData(168,168)]
    public void LocalCadenceAndBoundedCatchUp(int hours,int elapsed)
    {
        var now=new DateTimeOffset(2026,1,5,2,0,0,TimeSpan.FromHours(5));
        var policy=new BackupPolicy(Hours:hours,Enabled:true,Retries:1);
        Assert.Equal(now.AddHours(elapsed),policy.Next(now));
        var late=new Catalog(policy,now.AddDays(-9));
        var retry=late.Finish(now,false);
        Assert.Equal(now.AddMinutes(15),retry.Next);
        Assert.Equal(policy.Next(now.AddMinutes(15)),retry.Finish(now.AddMinutes(15),false).Next);
        Assert.Equal(policy.Next(now),late.Finish(now,true).Next);
    }
    [Fact]
    public void RejectInvalidAndDeduplicateAlerts()
    {
        Assert.Throws<InvalidDataException>(()=>new BackupPolicy(Minimum:0).Validate());
        Assert.Throws<InvalidDataException>(()=>new BackupPolicy(Hours:2).Validate());
        var state=new Catalog(new());
        var job=new Job(Guid.NewGuid(),Purpose.Manual,Stage.Queued,DateTimeOffset.UtcNow);
        Assert.Throws<InvalidOperationException>(()=>job.Move(Stage.Completed,job.At));
        state.Notify(job.Id,"failed",job.At);
        state.Notify(job.Id,"failed",job.At.AddSeconds(2));
        Assert.Single(state.Events);
        Assert.True(state.Overdue(job.At));
    }
}
