using Gymvoryn.Devices.Core;

namespace Gymvoryn.Tests;

public class ControllerTestsPolicy
{
    private static readonly Guid Member=Guid.NewGuid();
    private static readonly AccessGroup Rule=new("Morning","",[1],Member,null,null,
        new(2026,1,1),new(2026,12,31),true,false,[new(1,1320,120),new(1,1380,1440)],[]);
    internal static AccessPlan Plan(Guid branch, Guid installation, Guid controller, Guid member) =>
        new(Guid.NewGuid(),branch,installation,controller,1,[new(1,"Entrance","Main",1,2,true)],
            [Rule with {Member=member}]);
    private readonly AccessPlan plan=Plan(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Member);
    [Fact]
    public void OvernightAndHoliday()
    {
        var monday=new DateTime(2026,1,5,23,0,0);
        Assert.True(Rule.Open(monday));
        Assert.True(Rule.Open(monday.AddHours(2)));
        Assert.False(Rule.Open(monday.AddHours(3)));
        Assert.False((Rule with {Holidays=[new(2026,1,6)]}).Open(monday.AddHours(2)));
        Assert.False(Rule.Open(monday.AddYears(1)));
    }
    [Fact]
    public void ValidateReaderAndSchedule()
    {
        var profile=DeviceCatalog.Profiles.Single(p=>p.Model=="C3-100");
        Assert.True(plan.Valid(profile));
        Assert.False((plan with { Doors=[plan.Doors[0] with {Exit=1}]}).Valid(profile));
        Assert.False((plan with { Groups=[Rule with {Windows=[new(2,5,5)]}]}).Valid(profile));
    }
    [Theory]
    [InlineData("settlement_unverified")]
    [InlineData("account")]
    [InlineData("expired")]
    [InlineData("frozen")]
    [InlineData("visits_unverified")]
    [InlineData("eligible")]
    public void NeverOverrideMembership(string reason)
    {
        var at=new DateTime(2026,1,5,23,0,0);
        Assert.Equal(reason,plan.Evaluate(plan.Branch,Member,null,1,"Main",at,reason));
        Assert.Equal("door",plan.Evaluate(plan.Branch,Member,null,2,"Main",at,reason));
        Assert.Equal("branch",plan.Evaluate(Guid.NewGuid(),Member,null,1,"Main",at,reason));
        var denied=plan with {Groups=[Rule,Rule with {Name="Stop",Revoked=true}]};
        Assert.Equal("revoked",denied.Evaluate(plan.Branch,Member,null,1,"Main",at,reason));
    }
    [Fact]
    public void InterruptedDeploymentCannotBecomeVerified()
    {
        var state=new PermissionProgress(3).Move(3,PermissionStep.Processing)
            .Move(3,PermissionStep.Delivered).Move(3,PermissionStep.UnknownOutcome);
        Assert.Equal(0,state.Verified);
        Assert.Throws<InvalidDataException>(()=>state.Move(3,PermissionStep.Completed));
        Assert.Throws<InvalidDataException>(()=>state.Move(2,PermissionStep.Acknowledged));
    }
    [Theory]
    [InlineData(AccessSignal.Denied)]
    [InlineData(AccessSignal.Opened)]
    [InlineData(AccessSignal.Granted)]
    [InlineData(AccessSignal.UnknownCredential)]
    public void StatusIsNotAttendance(AccessSignal signal)
    {
        var scope=new DeviceScope(Guid.NewGuid(),plan.Branch,plan.Installation,plan.Controller);
        var e=new PanelEvent(plan.Controller,1,1,"test",new(2026,1,1),signal,"100");
        var item=PanelObservation.Normalize(scope,plan,e,Member,TimeZoneInfo.Utc,DateTimeOffset.UtcNow);
        Assert.False(item.AttendanceCandidate);
        Assert.Throws<InvalidDataException>(()=>PanelObservation.Normalize(scope with {Branch=Guid.NewGuid()},
            plan,e,Member,TimeZoneInfo.Utc,DateTimeOffset.UtcNow));
    }
    [Fact]
    public void StalePolicyFailsClosed()
    {
        var now=DateTimeOffset.UtcNow;
        var scope=new DeviceScope(Guid.NewGuid(),plan.Branch,plan.Installation,plan.Controller);
        var p=new OfflinePolicy(scope,2,now,now.AddDays(1),1);
        Assert.True(p.Fresh(scope,2,now,true));
        Assert.False(p.Fresh(scope,2,now,false));
        Assert.False(p.Fresh(scope,2,now.AddHours(1),true));
        Assert.False(p.Fresh(scope,3,now,true));
    }
}
