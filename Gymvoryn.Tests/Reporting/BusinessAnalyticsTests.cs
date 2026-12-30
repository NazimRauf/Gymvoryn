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
        Assert.Equal(1,summary.ActiveByPackageVersion["BASIC@v1"]);
    }

    [Fact]
    public void KeepsActivePackageVersionsDistinctForHistoricalPriceAttribution()
    {
        var summary=MembershipAnalyticsBuilder.Build(new(new(2026,1,1),new(2026,12,31)),
            [new("Active","BASIC",new(2026,1,1),new(2027,1,1),1),
             new("Active","BASIC",new(2026,1,1),new(2027,1,1),2)],[]);

        Assert.Equal(2,summary.ActiveByPlan["BASIC"]);
        Assert.Equal(1,summary.ActiveByPackageVersion["BASIC@v1"]);
        Assert.Equal(1,summary.ActiveByPackageVersion["BASIC@v2"]);
    }

    [Fact]
    public void CountsExpiryWindowsFromVersionedActiveMembershipEnds()
    {
        var range=new AnalyticsRange(new(2026,12,1),new(2026,12,31));
        var summary=MembershipAnalyticsBuilder.Build(range,
            [new("Active","BASIC",new(2026,12,1),new(2027,1,7)),
             new("Active","PLUS",new(2026,12,1),new(2027,1,15)),
             new("Active","PLUS",new(2026,12,1),new(2027,1,30)),
             new("Expired","BASIC",new(2026,1,1),new(2026,12,31)),
             new("Frozen","BASIC",new(2026,12,1),new(2027,1,2))],[]);

        Assert.Equal(3,summary.Active);
        Assert.Equal(1,summary.Frozen);
        Assert.Equal(1,summary.ExpiringWithin7Days);
        Assert.Equal(2,summary.ExpiringWithin15Days);
        Assert.Equal(3,summary.ExpiringWithin30Days);
        Assert.Equal(2,summary.ActiveByPlan["PLUS"]);
    }

    [Fact]
    public void AggregatesAttendanceByLocalHourAndIsoWeekdayWithoutCountingUniqueMemberTwice()
    {
        var range=new AnalyticsRange(new(2026,12,28),new(2027,1,3));
        var member=Guid.NewGuid();
        var report=AttendanceTimeAnalyticsBuilder.Build(range,
            [new(Guid.NewGuid(),member,new(2026,12,31),true,18),
             new(Guid.NewGuid(),member,new(2026,12,31),true,18),
             new(Guid.NewGuid(),Guid.NewGuid(),new(2027,1,3),true,9),
             new(Guid.NewGuid(),Guid.NewGuid(),new(2027,1,3),false,10)]);

        Assert.Equal(3,report.RecordedEntries);
        Assert.Equal(2,report.UniqueMembers);
        Assert.Equal(18,report.PeakHour);
        Assert.Equal(new AttendanceHour(18,2,1),Assert.Single(report.ByHour,x=>x.Hour==18));
        Assert.Contains(new AttendanceWeekday(4,2,1),report.ByWeekday);
        Assert.Contains(new AttendanceWeekday(7,1,1),report.ByWeekday);
    }

    [Fact]
    public void AgesOutstandingInvoicesByActualDueDateAndVerifiedAllocations()
    {
        var asOf=new DateOnly(2026,12,31);
        var tenant=Guid.NewGuid();
        var branch=Guid.NewGuid();
        var member=Guid.NewGuid();
        var events=new List<Gymvoryn.Domain.Members.FinancialEvent>();
        Guid Invoice(DateOnly? due,decimal amount)
        {
            var id=Guid.NewGuid();
            var command=new Gymvoryn.Domain.Members.FeeCommand(id,branch,member,0,"invoice","PKR",amount,Due:due);
            Gymvoryn.Domain.Members.JournalEntry[] journal=due is null?[]:
                [new("Receivable",amount,0),new("Contract charges",0,amount)];
            events.Add(new(tenant,Guid.NewGuid(),new DateTimeOffset(asOf.ToDateTime(TimeOnly.MinValue),TimeSpan.Zero),
                asOf,events.Count+1,command,"invoice",journal));
            return id;
        }
        Invoice(new(2027,1,1),40);
        var partial=Invoice(new(2026,12,30),100);
        Invoice(new(2026,11,30),60);
        Invoice(new(2026,10,31),70);
        Invoice(new(2026,10,1),80);
        Invoice(null,25);
        var paymentId=Guid.NewGuid();
        var allocation=new Gymvoryn.Domain.Members.FeeAllocation(partial,25);
        var payment=new Gymvoryn.Domain.Members.FeeCommand(paymentId,branch,member,0,"payment","PKR",25,
            Method:"Cash",Allocations:[allocation]);
        events.Add(new(tenant,Guid.NewGuid(),DateTimeOffset.UtcNow,asOf,events.Count+1,payment,"payment",[]));
        var verifyId=Guid.NewGuid();
        var verify=new Gymvoryn.Domain.Members.FeeCommand(verifyId,branch,member,0,"verify","PKR",25,
            Source:paymentId,Allocations:[allocation]);
        events.Add(new(tenant,Guid.NewGuid(),DateTimeOffset.UtcNow,asOf,events.Count+1,verify,"verify",
            [new("Collections",25,0),new("Receivable",0,25)]));

        var report=ReceivableAgingBuilder.Build(asOf,events,"PKR");

        Assert.Equal(new ReceivableAgingBucket(1,40),report.Current);
        Assert.Equal(new ReceivableAgingBucket(1,75),report.Days1To30);
        Assert.Equal(new ReceivableAgingBucket(1,60),report.Days31To60);
        Assert.Equal(new ReceivableAgingBucket(1,70),report.Days61To90);
        Assert.Equal(new ReceivableAgingBucket(1,80),report.Over90);
        Assert.Equal(new ReceivableAgingBucket(1,25),report.MissingDueDate);
    }

    [Fact]
    public void SeparatesInvoiceBasisCollectionsIncomeExpensesAndExternalCashMovement()
    {
        var range=new AnalyticsRange(new(2026,12,1),new(2026,12,31));
        var events=new[]
        {
            Event("verify",Guid.NewGuid(),[new("Collections",100,0),new("Receivable",0,100)],new(2026,12,1)),
            Event("refund",Guid.NewGuid(),[new("Receivable",10,0),new("Collections",0,10)],new(2026,12,2)),
            Event("invoice",Guid.NewGuid(),[new("Receivable",200,0),new("Contract charges",0,200)],new(2026,12,3)),
            Event("income",Guid.Empty,[new("GL/BANK",20,0),new("Income/OTHER",0,20)],new(2026,12,4)),
            Event("direct",Guid.Empty,[new("Expense/RENT",5,0),new("GL/BANK",0,5)],new(2026,12,5)),
            Event("transfer",Guid.Empty,[new("GL/CASH",7,0),new("GL/BANK",0,7)],new(2026,12,6)),
            Event("opening",Guid.Empty,[new("GL/CASH",500,0),new("Opening equity",0,500)],new(2026,12,7))
        };
        var summary=FinancialAnalyticsBuilder.Build(range,events,"PKR");

        Assert.Equal(100,summary.CashReceived);
        Assert.Equal(10,summary.Refunds);
        Assert.Equal(90,summary.NetCollections);
        Assert.Equal(200,summary.InvoicedCharges);
        Assert.Equal(20,summary.OtherIncome);
        Assert.Equal(5,summary.OperatingExpenses);
        Assert.Equal(215,summary.ManagementOperatingResult);
        Assert.Equal(120,summary.CashInflow);
        Assert.Equal(15,summary.CashOutflow);
        Assert.Equal(105,summary.NetCashMovement);
    }

    [Fact]
    public void RejectsDuplicateAndUnbalancedFinancialJournalEvents()
    {
        var row=Event("income",Guid.Empty,[new("GL/BANK",10,0),new("Income/OTHER",0,10)],new(2026,12,1));
        var range=new AnalyticsRange(new(2026,12,1),new(2026,12,31));
        Assert.Throws<InvalidDataException>(()=>FinancialAnalyticsBuilder.Build(range,[row,row],"PKR"));
        Assert.Throws<InvalidDataException>(()=>FinancialAnalyticsBuilder.Build(range,
            [row with { Journal=[new("GL/BANK",10,0)] }],"PKR"));
    }

    private static Gymvoryn.Domain.Members.FinancialEvent Event(string action,Guid member,
        Gymvoryn.Domain.Members.JournalEntry[] journal,DateOnly day)
    {
        var operation=Guid.NewGuid();
        var command=new Gymvoryn.Domain.Members.FeeCommand(operation,Guid.NewGuid(),member,0,action,"PKR");
        return new(Guid.NewGuid(),Guid.NewGuid(),new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue),TimeSpan.Zero),
            day,1,command,"digest",journal);
    }
}
