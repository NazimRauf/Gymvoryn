using Gymvoryn.Devices.Core;
using Gymvoryn.Devices.Core.Hikvision;

namespace Gymvoryn.Tests;

public partial class HikvisionTests
{
    private sealed class Journal : IPullJournal
    {
        internal long Offset;
        internal bool Fail=true;
        internal HashSet<string> Ids=[];
        public Task<long> Position(Guid device,CancellationToken token)=>Task.FromResult(Offset);
        public Task Commit(Guid device,long expected,IReadOnlyList<Scan> rows,bool simulated,CancellationToken token)
        {
            Assert.True(simulated);
            Assert.Equal(Offset,expected);
            Assert.InRange(rows.Count,1,100);
            if(Fail && Offset==100)throw new IOException();
            foreach(var row in rows)Ids.Add(row.EventId);
            Offset+=rows.Count;
            return Task.CompletedTask;
        }
    }
    [Fact]
    public async Task InterruptedFeedRestartsAtLastPageAndCancels()
    {
        var journal=new Journal();
        var feed=new SyntheticFeed(Guid.NewGuid(),SyntheticProfile.HikvisionTerminal);
        var row=new Scan("0","member",new(2026,1,1),Direction.In);
        for(int i=0;i<201;i++)feed.Emit(row with {EventId=i.ToString()});
        await Assert.ThrowsAsync<IOException>(()=>feed.Listen(journal,default));
        Assert.Equal(100,journal.Offset);
        journal.Fail=false;
        feed.Emit(row);
        Assert.Equal(102,await feed.CatchUp(journal,default));
        Assert.Equal(201,journal.Ids.Count);
        using var cancel=new CancellationTokenSource(30);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>feed.Listen(journal,cancel.Token));
        Assert.Throws<InvalidDataException>(()=>feed.Emit(row with {WallTime=DateTime.UtcNow}));
    }
    [Theory]
    [InlineData("DS-K27M01",1)]
    [InlineData("DS-K27M02",2)]
    [InlineData("DS-K27M04",4)]
    public void ModuleCapacityIsScopedToModel(string model,int count)
    {
        var p=new HikvisionPort(model,"ISAPI").Profile;
        Assert.Equal(count,p.Doors);
        Assert.True(p.SupportsPlanning("ISAPI"));
        Assert.False(p.SupportsPlanning("Controller SDK"));
    }
}
