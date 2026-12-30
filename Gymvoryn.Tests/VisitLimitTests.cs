using Gymvoryn.Devices.Core;

namespace Gymvoryn.Tests;

public class VisitLimitTests
{
    private static readonly DateTimeOffset Start=new(2026,1,5,8,0,0,TimeSpan.FromHours(5));
    private static CountedVisit Visit(int minutes)
    {
        var at=Start.AddMinutes(minutes);
        return new(Guid.NewGuid(),DateOnly.FromDateTime(at.DateTime),at);
    }

    [Fact]
    public void DistinctEntriesAndCalendarLimits()
    {
        var first=Visit(0);
        Assert.Equal("duplicate",new VisitLimits().Check([first],first));
        Assert.Equal("eligible",new VisitLimits(2).Check([first,first],Visit(20)));
        Assert.Equal("daily_limit",new VisitLimits(1).Check([first],Visit(20)));
        Assert.Equal("weekly_limit",new VisitLimits(Weekly:1).Check([first],Visit(1440)));
        Assert.Equal("monthly_limit",new VisitLimits(Monthly:1).Check([first],Visit(7*1440)));
        Assert.Equal("eligible",new VisitLimits(1,1,1).Check([first],Visit(28*1440)));
        var rule=new VisitLimits(1,ReentryMinutes:10,MinimumMinutes:30);
        Assert.Equal("reentry",rule.Check([first],Visit(9)));
        Assert.Equal("visit_interval",rule.Check([first],Visit(10)));
        Assert.Equal("daily_limit",rule.Check([first],Visit(30)));
        Assert.Equal("clock_rollback",rule.Check([first],Visit(-1)));
    }
}
