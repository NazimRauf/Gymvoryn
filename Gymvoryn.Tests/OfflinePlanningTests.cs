using Gymvoryn.Devices.Core;

namespace Gymvoryn.Tests;

public class OfflinePlanningTests
{
    private readonly DateTimeOffset now=new(2026,12,31,19,0,0,TimeSpan.Zero);

    [Fact]
    public void ClockAndReadbackAreIndependentOfQueuedRevisions()
    {
        var wall=new DateTime(2027,1,1);
        var sample=ClockSample.Observe("Asia/Karachi",wall,now);
        Assert.Equal(TimeSpan.Zero,sample.Drift);
        Assert.Equal(TimeSpan.FromHours(5),ClockSample.Observe("UTC",wall,now).Drift);
        Assert.True(ClockSample.Observe(sample.Zone,wall.AddMinutes(-1),now.AddMinutes(1),sample).Rollback);
        var state=new OfflineState(3,3,3,now,now,now,now.AddHours(1),sample);
        DeploymentState Check(OfflineState s,int minutes=0)=>s.Assess(now.AddMinutes(minutes),TimeSpan.FromMinutes(5),TimeSpan.FromSeconds(30));
        Assert.Equal(DeploymentState.ReadBack,Check(state));
        Assert.Equal(DeploymentState.Stale,Check(state,6));
        Assert.Equal(DeploymentState.Expired,Check(state,60));
        Assert.Equal(DeploymentState.Unknown,Check(state with {Verified=null}));
        Assert.Equal(DeploymentState.Synthetic,Check(state with {Synthetic=true}));
        Assert.Equal(DeploymentState.RevocationPending,Check(state with {Revocation=true}));
        Assert.Equal(DeploymentState.ReconciliationRequired,Check(state with {Desired=4}));
    }

    [Fact]
    public void NoCandidateIsPhysicallyEnabledAndConstraintsAreNeverDropped()
    {
        var plan=ControllerTestsPolicy.Plan(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
        foreach(var p in DeviceCatalog.Profiles)
        {
            Assert.DoesNotContain("Verified",CapabilityMatrix.For(p).Values);
            var result=PermissionPlan.Compile(p,plan,1,now,now.AddHours(2),TimeSpan.FromDays(1),true);
            Assert.False(result.PhysicalDeployment);
            Assert.Contains("unverified_contract_and_capacity",result.Blockers);
            Assert.Equal(now.AddHours(2),result.Until);
        }
        var panel=DeviceCatalog.Profiles.Single(p=>p.Model=="C3-100");
        var blocked=PermissionPlan.Compile(panel,plan,2,now,now.AddDays(2),TimeSpan.FromHours(1),true,
            new(1,1,1,1,1,1,true,false,false,true,false,false));
        Assert.Equal(5,blocked.Blockers.Length);
        Assert.Equal(now.AddHours(1),blocked.Until);
    }
}
