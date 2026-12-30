using Gymvoryn.Devices.Core;

namespace Gymvoryn.Tests;

public class TimeSlotTests
{
    private readonly DateTime monday=new(2026,1,5);
    private static TimeSlot Slot(int start,int end)=>new(Guid.NewGuid(),start.ToString(),"",start,end,[1],
        new(2026,1,1),null,true,false,[]);

    [Fact]
    public void MidnightHolidayGraceAndExplicitFullDay()
    {
        var night=Slot(1260,0);
        Assert.True(night.Open(monday.AddHours(21)));
        Assert.False(night.Open(monday.AddDays(1)));
        Assert.True((night with {Grace=5}).Open(monday.AddDays(1).AddMinutes(4)));
        Assert.False((night with {Grace=5}).Open(monday.AddDays(1).AddMinutes(5)));
        var overnight=night with {End=120};
        Assert.True(overnight.Open(monday.AddHours(25)));
        Assert.False((overnight with {Holidays=[new(2026,1,6)]}).Open(monday.AddHours(25)));
        Assert.False(Slot(0,0).Valid);
        var all=Slot(0,1440) with {FullDay=true};
        Assert.True(all.Valid);
        Assert.True(all.Open(monday.AddHours(23).AddMinutes(59)));
        Assert.False(all.Open(monday.AddDays(1)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    public void UnionAndVersionBoundOverrides(int count)
    {
        var member=Guid.NewGuid();
        var plan=ControllerTestsPolicy.Plan(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),member);
        var slots=Enumerable.Range(1,count).Select(i=>Slot(60*i,60*i+90)).ToArray();
        var extra=Slot(900,1020);
        var package=plan.Groups[0] with {Member=null,Package="BASIC",PackageVersion=2,Windows=[],
            SlotIds=slots.Select(x=>x.Id).ToArray()};
        var personal=plan.Groups[0] with {Name="Extra",Windows=[],SlotIds=[extra.Id]};
        plan=plan with {Slots=[..slots,extra],Groups=[package,personal]};
        Assert.True(plan.Valid(DeviceCatalog.Profiles.Single(x=>x.Model=="C3-100")));
        string Check(int hour,string mode,int version=2)=>(plan with {Groups=[package,personal with {Mode=mode}]})
            .Evaluate(plan.Branch,member,"BASIC",1,"Main",monday.AddHours(hour),"eligible",version);
        Assert.Equal("eligible",Check(count,"inherit"));
        Assert.Equal("schedule",Check(count,"inherit",1));
        Assert.Equal("schedule",Check(1,"replace"));
        Assert.Equal("eligible",Check(15,"replace"));
        Assert.Equal("eligible",Check(15,"add"));
        Assert.Equal("schedule",Check(1,"restrict"));
        Assert.Equal("schedule",Check(15,"restrict"));
        Assert.Equal("schedule",Check(10,"add"));
        Assert.Equal("door",plan.Evaluate(plan.Branch,member,"BASIC",2,"Main",monday,"eligible",2));
        Assert.Equal("branch",plan.Evaluate(Guid.NewGuid(),member,"BASIC",1,"Main",monday,"eligible",2));
    }
}
