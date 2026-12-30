using Gymvoryn.Domain.Members;
using Gymvoryn.Domain.Common;
namespace Gymvoryn.Tests.Database;

public class MembershipTests
{
    internal static MembershipPlanVersion Plan(Guid b) => new(b, "FLEX", 1, "Flexible", "Synthetic terms", "month", 1, 100, 10, "PKR", true, true, true, 15, true, 480, 1200, 7);
    [Theory]
    [InlineData("month", 1, "2024-01-31", "2024-02-29")]
    [InlineData("year", 1, "2024-02-29", "2025-02-28")]
    [InlineData("month", 3, "2025-11-30", "2026-02-28")]
    [InlineData("week", 1, "2025-12-28", "2026-01-04")]
    [InlineData("day", 1, "2024-02-29", "2024-03-01")]
    public void Calendar(string unit, int length, string from, string to)
    {
        var plan = Plan(Guid.NewGuid()) with { Unit = unit, Duration = length };
        var start = DateOnly.Parse(from);
        var term = MembershipPeriod.Assign(Guid.NewGuid(), plan, start, start, 0, null);
        Assert.Equal(DateOnly.Parse(to), term.End);
        Assert.Equal("Expired", term.Status(term.End));
        Assert.Equal("Active", term.Status(term.End.AddDays(-1)));
    }
    [Fact]
    public void Renewal()
    {
        var today = new DateOnly(2026, 1, 15);
        var p = Plan(Guid.NewGuid());
        var first = MembershipPeriod.Assign(Guid.NewGuid(), p, today, today, 0, null);
        Assert.Throws<BusinessRuleException>(() => MembershipPeriod.Assign(Guid.NewGuid(), p, today, today, 0, first));
        var next = MembershipPeriod.Assign(Guid.NewGuid(), p with { Version = 2, Price = 200 }, today, first.End, 15, first);
        Assert.Equal(100, first.Plan.Price);
        Assert.Equal(0, next.Joining);
        Assert.Equal("Scheduled", next.Status(today));
        var late = next.End.AddDays(10);
        Assert.Equal(late, MembershipPeriod.Assign(Guid.NewGuid(), p, late, late, 0, next).Start);
    }
    [Fact]
    public void Freeze()
    {
        var day = new DateOnly(2026, 1, 15);
        var p = Plan(Guid.NewGuid());
        var term = MembershipPeriod.Assign(Guid.NewGuid(), p, day, day, 0, null);
        Assert.Throws<BusinessRuleException>(() => term.Change("freeze", day, day.AddDays(16), "Travel"));
        var frozen = term.Change("freeze", day, day.AddDays(6), "Travel");
        Assert.Equal("Frozen", frozen.Status(day));
        Assert.Throws<BusinessRuleException>(() => frozen.Change("freeze", day, day.AddDays(1), "Overlap"));
        var resumed = frozen.Change("resume", day.AddDays(2), null, "Back");
        Assert.Equal(term.End.AddDays(2), resumed.End);
        var m = new Member(Guid.NewGuid(), Guid.NewGuid(), p.Branch, day, MemberStatus.Active, 1, new("Synthetic", new("123456789", null, null, null)));
        var time = day.ToDateTime(new(9, 0));
        Assert.True(MembershipEligibility.Check(m, p.Branch, term, time).Allowed);
        Assert.Equal("period",MembershipEligibility.Check(m,p.Branch,frozen,time).Reason);
        Assert.Equal("period",MembershipEligibility.Check(m,p.Branch,term,term.End.ToDateTime(new(9,0))).Reason);
        var paidOnly=term with {Plan=p with {RequireSettlement=true}};
        Assert.Equal("settlement_unverified",MembershipEligibility.Check(m,p.Branch,paidOnly,time).Reason);
        Assert.True(MembershipEligibility.Check(m,p.Branch,paidOnly,time,true).Allowed);
        Assert.False(MembershipEligibility.Check(m, Guid.NewGuid(), term, time).Allowed);
        Assert.False(MembershipEligibility.Check(m with { Status = MemberStatus.Suspended }, p.Branch, term, time).Allowed);
        Assert.False(MembershipEligibility.Check(m, p.Branch, term, time.AddHours(12)).Allowed);
    }
}
