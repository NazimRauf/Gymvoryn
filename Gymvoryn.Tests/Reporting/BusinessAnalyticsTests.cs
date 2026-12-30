using Gymvoryn.Application.Reporting;

namespace Gymvoryn.Tests.Reporting;

public sealed class BusinessAnalyticsTests
{
    [Fact]
    public void BuildsInclusiveDailyAggregatesAndKeepsCollectionsSeparateFromIncome()
    {
        var member=Guid.NewGuid();
        var report=AnalyticsBuilder.Build(new(new(2026,12,30),new(2027,1,1)),
            [new(member,new(2026,12,30),true),new(Guid.NewGuid(),new(2027,1,2),false)],
            [new(Guid.NewGuid(),member,new(2026,12,30),true),new(Guid.NewGuid(),member,new(2026,12,30),true),
             new(Guid.NewGuid(),member,new(2027,1,1),false)],
            [new(Guid.NewGuid(),new(2026,12,30),"PKR",100,80,10),new(Guid.NewGuid(),new(2027,1,1),"USD",50,40,5)],
            "PKR");

        Assert.Equal(2,report.Registered);
        Assert.Equal(1,report.Active);
        Assert.Equal(1,report.NewMembers);
        Assert.Equal(2,report.ConfirmedEntries);
        Assert.Equal(1,report.UniqueVisitors);
        Assert.Equal(100,report.Collections);
        Assert.Equal(80,report.Income);
        Assert.Equal(10,report.Expenses);
        Assert.Equal(new DateOnly(2027,1,1),report.Daily[2].Day);
        Assert.Equal(0,report.Daily[2].Collections);
    }

    [Fact]
    public void RejectsInvalidWindowsAndDuplicateSourceIdentities()
    {
        Assert.Throws<ArgumentOutOfRangeException>(()=>new AnalyticsRange(new(2025,1,1),new(2026,1,2)).Days);
        var member=Guid.NewGuid();
        var operation=Guid.NewGuid();
        var range=new AnalyticsRange(new(2026,1,1),new(2026,1,2));
        Assert.Throws<InvalidDataException>(()=>AnalyticsBuilder.Build(range,[],
            [new(operation,member,new(2026,1,1),true),new(operation,member,new(2026,1,1),true)],[],"PKR"));
        Assert.Throws<ArgumentException>(()=>AnalyticsBuilder.Build(range,[],[],[],"pkr"));
    }

    [Fact]
    public void SeparatesMembershipStatesAndCountsAssignmentsWithinInclusiveWindow()
    {
        var range=new AnalyticsRange(new(2026,12,1),new(2026,12,31));
        var summary=MembershipAnalyticsBuilder.Build(range,
            [new("Active","BASIC"),new("Frozen","BASIC"),new("Expired","PLUS"),new("Cancelled","VIP")],
            [new(new(2026,12,1),"assign"),new(new(2026,12,31),"renew"),new(new(2027,1,1),"renew")]);

        Assert.Equal(1,summary.Active);
        Assert.Equal(1,summary.Frozen);
        Assert.Equal(1,summary.Expired);
        Assert.Equal(1,summary.Cancelled);
        Assert.Equal(1,summary.Assignments);
        Assert.Equal(1,summary.Renewals);
        Assert.Equal(1,summary.ActiveByPlan["BASIC"]);
    }
}
