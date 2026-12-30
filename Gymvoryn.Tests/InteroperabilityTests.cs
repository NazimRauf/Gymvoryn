using Gymvoryn.Devices.Core;
using Gymvoryn.Devices.Core.Dahua;
using Gymvoryn.Devices.Core.Hikvision;

namespace Gymvoryn.Tests;

public class InteroperabilityTests
{
    private sealed class Journal(Dictionary<Guid,List<Scan>> rows) : IPullJournal
    {
        public Task<long> Position(Guid device,CancellationToken token) =>
            Task.FromResult((long)(rows.GetValueOrDefault(device)?.Count??0));
        public async Task Commit(Guid device,long expected,IReadOnlyList<Scan> page,bool simulated,CancellationToken token)
        {
            Assert.True(simulated);
            Assert.Equal(expected,await Position(device,token));
            if(!rows.ContainsKey(device)) rows.Add(device,[]);
            rows[device].AddRange(page);
        }
    }

    [Fact]
    public async Task EqualOffsetsAndEventIdsRemainIndependent()
    {
        var rows=new Dictionary<Guid,List<Scan>>();
        var a=Guid.NewGuid();
        var b=Guid.NewGuid();
        var hik=new SyntheticFeed(a,SyntheticProfile.HikvisionTerminal);
        var dahua=new SyntheticDahuaFeed(b,SyntheticProfile.DahuaTerminal);
        var scan=new Scan("1","100",new(2026,1,1),Direction.In);
        hik.Emit(scan);
        dahua.Emit(scan);
        Assert.Equal(1,await hik.CatchUp(new Journal(rows),default));
        Assert.Equal(1,await dahua.CatchUp(new Journal(rows),default));
        Assert.Equal(0,await hik.CatchUp(new Journal(rows),default));
        Assert.Equal(0,await dahua.CatchUp(new Journal(rows),default));
        Assert.Equal(scan,Assert.Single(rows[a]));
        Assert.Equal(scan,Assert.Single(rows[b]));
        var panel=new SyntheticPanel(1,b);
        panel.Emit(new(b,1,1,"1",scan.WallTime,AccessSignal.Entry,"100"),DateTimeOffset.UtcNow);
        Assert.Single(panel.Read(0,1));
        Assert.Empty(panel.Read(1,1));
        Assert.Throws<InvalidDataException>(()=>dahua.Emit(scan with { User="other" }));
    }

    [Fact]
    public void EnrollmentIsRevisionedSyntheticAndMappingBound()
    {
        var r=new EnrollmentRequest(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),0,"request",Factors.Face|Factors.Card,Guid.NewGuid());
        EnrollmentRecord Apply(EnrollmentRecord? last,EnrollmentRequest input)=>EnrollmentRecord.Apply(last,input,EnrollmentRecord.All);
        Assert.Equal(EnrollmentStatus.Unsupported,EnrollmentRecord.Apply(null,r,Factors.Face).Status);
        var first=Apply(null,r);
        Assert.Equal(first,Apply(first,r));
        var next=r with { Operation=Guid.NewGuid(),Expected=1,Action="simulate" };
        Assert.Throws<InvalidDataException>(()=>Apply(first,next with {Mapping=Guid.NewGuid()}));
        Assert.Throws<InvalidDataException>(()=>Apply(first,next with {Branch=Guid.NewGuid()}));
        var enrolled=Apply(first,next);
        Assert.Equal(EnrollmentStatus.SyntheticEnrollment,enrolled.Status);
        var replace=next with {Operation=Guid.NewGuid(),Expected=2,Action="replace",Card=Guid.NewGuid()};
        Assert.Equal(EnrollmentStatus.PendingEnrollment,Apply(enrolled,replace).Status);
        Assert.Equal(EnrollmentStatus.RevocationPending,Apply(enrolled,replace with {Action="revoke",Card=r.Card}).Status);
    }
}
