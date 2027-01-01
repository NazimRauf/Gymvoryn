using Gymvoryn.Application.Reporting;

namespace Gymvoryn.Tests.Reporting;

public sealed class BusinessAnalyticsTests
{
    [Fact]
    public void ResolvesEqualLengthComparisonsAndUsesNullPercentForZeroBaseline()
    {
        var current=new AnalyticsRange(new(2024,3,1),new(2024,3,31));
        var month=ReportComparisonBuilder.Resolve(current,"previous-month");
        Assert.Equal(new AnalyticsRange(new(2024,2,1),new(2024,2,29)),month.Previous);
        var year=ReportComparisonBuilder.Resolve(new(new(2025,3,1),new(2025,3,31)),"previous-year");
        Assert.Equal(new AnalyticsRange(new(2024,3,1),new(2024,3,31)),year.Previous);
        var equivalent=ReportComparisonBuilder.Build(new(new(2026,12,1),new(2026,12,2)),"previous-equivalent",
            new Dictionary<string,decimal>{{"finance.collections",125m},{"members.newRegistrations",4m}},
            new Dictionary<string,decimal>{{"finance.collections",100m},{"members.newRegistrations",0m}});
        Assert.True(equivalent.Available);
        Assert.Equal(new DateOnly(2026,11,29),equivalent.PreviousFrom);
        Assert.Equal(25m,equivalent.Metrics["finance.collections"].AbsoluteChange);
        Assert.Equal(25m,equivalent.Metrics["finance.collections"].PercentageChange);
        Assert.Null(equivalent.Metrics["members.newRegistrations"].PercentageChange);
    }

    [Fact]
    public void NormalizesUnequalCalendarMonthComparisonsAndMarksMissingHistoryUnavailable()
    {
        var march=ReportComparisonBuilder.Resolve(new(new(2024,3,1),new(2024,3,31)),"previous-month");
        Assert.Equal(new AnalyticsRange(new(2024,2,1),new(2024,2,29)),march.Previous);
        var normalized=ReportComparisonBuilder.Build(new(new(2024,3,1),new(2024,3,31)),"previous-month",
            new Dictionary<string,decimal>{{"finance.collections",310m}},
            new Dictionary<string,decimal>{{"finance.collections",290m}});
        Assert.False(normalized.EqualDuration);
        Assert.Null(normalized.Metrics["finance.collections"].PercentageChange);
        Assert.Equal(10m,normalized.Metrics["finance.collections"].CurrentDailyAverage);
        Assert.Equal(10m,normalized.Metrics["finance.collections"].PreviousDailyAverage);
        Assert.Equal(0m,normalized.Metrics["finance.collections"].DailyAveragePercentageChange);
        var noHistory=ReportComparisonBuilder.Build(new(new(2026,12,1),new(2026,12,31)),"previous-equivalent",null,null);
        Assert.False(noHistory.Available);
        Assert.Equal("historical_data_unavailable",noHistory.Reason);
        Assert.Throws<ArgumentException>(()=>ReportComparisonBuilder.Resolve(new(new(2026,1,1),new(2026,1,1)),"invented"));
    }

    [Fact]
    public void MultiBranchWindowsUseEachBranchesLocalDateAndPreviousPeriod()
    {
        var karachi=Guid.NewGuid();
        var losAngeles=Guid.NewGuid();
        var now=new DateTimeOffset(2026,12,31,23,30,0,TimeSpan.Zero);
        var windows=BranchReportingWindowBuilder.Build(
            [new(karachi,"Asia/Karachi"),new(losAngeles,"America/Los_Angeles")],
            "UTC",null,null,now,"previous-equivalent").ToDictionary(x=>x.Branch);

        Assert.Equal(new DateOnly(2027,1,1),windows[karachi].Current.To);
        Assert.Equal(new DateOnly(2026,12,31),windows[losAngeles].Current.To);
        Assert.Equal(30,windows[karachi].Current.Days);
        Assert.Equal(30,windows[losAngeles].Current.Days);
        Assert.Equal(new DateOnly(2026,11,3),windows[karachi].Previous!.From);
        Assert.Equal(new DateOnly(2026,11,2),windows[losAngeles].Previous!.From);
    }

    [Fact]
    public void MultiBranchExplicitDateBoundsRemainCommonAcrossZones()
    {
        var one=Guid.NewGuid();
        var two=Guid.NewGuid();
        var from=new DateOnly(2028,2,28);
        var to=new DateOnly(2028,3,1);
        var windows=BranchReportingWindowBuilder.Build(
            [new(one,"Asia/Karachi"),new(two,"America/Los_Angeles")],"UTC",from,to,
            DateTimeOffset.UnixEpoch,"none");

        Assert.All(windows,x=>Assert.Equal(new AnalyticsRange(from,to),x.Current));
    }

    [Fact]
    public void MultiBranchCalendarPresetResolvesMonthAndComparisonInEachLocalZone()
    {
        var karachi=Guid.NewGuid();
        var losAngeles=Guid.NewGuid();
        var windows=BranchReportingWindowBuilder.Build(
            [new(karachi,"Asia/Karachi"),new(losAngeles,"America/Los_Angeles")],"UTC",null,null,
            new DateTimeOffset(2026,12,31,23,30,0,TimeSpan.Zero),"previous-month",
            today=>(new DateOnly(today.Year,today.Month,1),today)).ToDictionary(x=>x.Branch);

        Assert.Equal(new AnalyticsRange(new(2027,1,1),new(2027,1,1)),windows[karachi].Current);
        Assert.Equal(new AnalyticsRange(new(2026,12,1),new(2026,12,1)),windows[karachi].Previous);
        Assert.Equal(new AnalyticsRange(new(2026,12,1),new(2026,12,31)),windows[losAngeles].Current);
        Assert.Equal(new AnalyticsRange(new(2026,11,1),new(2026,11,30)),windows[losAngeles].Previous);
    }

    [Fact]
    public void VisitLimitUtilizationUsesConfiguredCapacityAndDeduplicatesObservations()
    {
        // May 31 is Sunday; June 1 is Monday. The two-day window touches two
        // weekly and two monthly policy buckets while retaining two daily buckets.
        var range=new AnalyticsRange(new DateOnly(2026,5,31),new DateOnly(2026,6,1));
        var member=Guid.NewGuid();
        var first=Guid.NewGuid();
        var result=VisitLimitUtilizationBuilder.Build(range,[new(member,2,4,8)],
            [new(first,member,new DateOnly(2026,5,31)),new(first,member,new DateOnly(2026,5,31)),
             new(Guid.NewGuid(),member,new DateOnly(2026,6,1)),new(Guid.NewGuid(),member,new DateOnly(2026,6,1))]);
        Assert.True(result.Available);
        Assert.Equal(75m,result.DailyPercent);
        Assert.Equal(37.5m,result.WeeklyPercent);
        Assert.Equal(18.75m,result.MonthlyPercent);
    }

    [Fact]
    public void VisitLimitUtilizationUsesOneWeeklyAndMonthlyBucketWithinCalendarPeriods()
    {
        var range=new AnalyticsRange(new DateOnly(2026,12,1),new DateOnly(2026,12,2));
        var member=Guid.NewGuid();
        var first=Guid.NewGuid();
        var result=VisitLimitUtilizationBuilder.Build(range,[new(member,2,4,8)],
            [new(first,member,new DateOnly(2026,12,1)),new(first,member,new DateOnly(2026,12,1)),
             new(Guid.NewGuid(),member,new DateOnly(2026,12,2)),new(Guid.NewGuid(),member,new DateOnly(2026,12,2))]);

        Assert.Equal(75m,result.DailyPercent);
        Assert.Equal(75m,result.WeeklyPercent);
        Assert.Equal(37.5m,result.MonthlyPercent);
    }

    [Fact]
    public void VisitLimitUtilizationDoesNotInventRatesForUncappedMembersOrIncompleteHistory()
    {
        var range=new AnalyticsRange(new DateOnly(2026,12,1),new DateOnly(2026,12,1));
        var member=Guid.NewGuid();
        var uncapped=VisitLimitUtilizationBuilder.Build(range,[new(member,null,null,null)],[]);
        Assert.True(uncapped.Available);
        Assert.Null(uncapped.DailyPercent);
        Assert.Equal(1,uncapped.UncappedMembers);
        var incomplete=VisitLimitUtilizationBuilder.Build(range,[new(member,1,null,null)],[],false);
        Assert.False(incomplete.Available);
        Assert.Equal("visit_history_limit",incomplete.Reason);
        Assert.Null(incomplete.DailyPercent);
    }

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
    public void CalculatesThirtyDayRetentionOnlyForDistinctMembersWithCompleteObservation()
    {
        var range=new AnalyticsRange(new(2026,1,1),new(2026,4,30));
        var renewedMember=Guid.NewGuid();
        var notRenewedMember=Guid.NewGuid();
        var summary=MembershipAnalyticsBuilder.Build(range,
            [new("Expired","BASIC",new(2025,11,1),new(2026,1,1),Member:renewedMember),
             new("Expired","PLUS",new(2025,12,1),new(2026,2,1),Member:renewedMember),
             new("Expired","BASIC",new(2025,12,1),new(2026,2,1),Member:notRenewedMember),
             new("Expired","VIP",new(2026,2,1),new(2026,4,20),Member:Guid.NewGuid())],
            [new(new(2026,2,1),"renew",renewedMember,new(2026,2,1))]);

        Assert.Equal(2,summary.RetentionEligibleMembers);
        Assert.Equal(1,summary.RetainedWithin30Days);
        Assert.Equal(1,summary.NotRenewedWithin30Days);
        Assert.Equal(50m,summary.RetentionRateWithin30Days);
        var noCohort=MembershipAnalyticsBuilder.Build(new(new(2026,4,1),new(2026,4,30)),
            [new("Expired","BASIC",new(2026,3,1),new(2026,4,20),Member:Guid.NewGuid())],[]);
        Assert.Null(noCohort.RetentionRateWithin30Days);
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
        Assert.Equal(24,report.ByHour.Length);
        Assert.Equal(7,report.ByWeekday.Length);
        Assert.Equal(168,report.ByWeekdayHour.Length);
        Assert.Contains(new AttendanceWeekday(4,2,1),report.ByWeekday);
        Assert.Contains(new AttendanceWeekday(7,1,1),report.ByWeekday);
        Assert.Equal(new AttendanceHeatCell(4,18,2,1),Assert.Single(report.ByWeekdayHour,x=>x.IsoDay==4&&x.Hour==18));
        Assert.Equal(new AttendanceHour(0,0,0),Assert.Single(report.ByHour,x=>x.Hour==0));
        Assert.Equal(new AttendanceWeekday(1,0,0),Assert.Single(report.ByWeekday,x=>x.IsoDay==1));
        Assert.Equal(new AttendanceHeatCell(1,0,0,0),Assert.Single(report.ByWeekdayHour,x=>x.IsoDay==1&&x.Hour==0));
    }

    [Fact]
    public void EmptyAttendanceStillReturnsStableLocalTimeAxesAndNoPeak()
    {
        var range=new AnalyticsRange(new(2026,12,28),new(2027,1,3));
        var report=AttendanceTimeAnalyticsBuilder.Build(range,[]);

        Assert.Equal(0,report.RecordedEntries);
        Assert.Equal(0,report.UniqueMembers);
        Assert.Null(report.PeakHour);
        Assert.Equal(Enumerable.Range(0,24),report.ByHour.Select(x=>x.Hour));
        Assert.All(report.ByHour,x=>Assert.Equal(new AttendanceHour(x.Hour,0,0),x));
        Assert.Equal(Enumerable.Range(1,7),report.ByWeekday.Select(x=>x.IsoDay));
        Assert.Equal(168,report.ByWeekdayHour.Length);
        Assert.All(report.ByWeekdayHour,x=>Assert.Equal(0,x.RecordedEntries));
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
    public void ReportsInvoiceAndPaymentStatesFromLedgerAllocations()
    {
        var asOf=new DateOnly(2026,12,31); var tenant=Guid.NewGuid(); var branch=Guid.NewGuid(); var member=Guid.NewGuid();
        var events=new List<Gymvoryn.Domain.Members.FinancialEvent>();
        Guid Invoice(decimal amount,DateOnly due)
        {
            var id=Guid.NewGuid(); var command=new Gymvoryn.Domain.Members.FeeCommand(id,branch,member,0,"invoice","PKR",amount,Due:due);
            events.Add(new(tenant,Guid.NewGuid(),DateTimeOffset.UtcNow,asOf,events.Count+1,command,"invoice",
                [new("Receivable",amount,0),new("Contract charges",0,amount)])); return id;
        }
        void Payment(Guid invoice,decimal amount,bool verify)
        {
            var id=Guid.NewGuid(); var allocation=new Gymvoryn.Domain.Members.FeeAllocation(invoice,amount);
            events.Add(new(tenant,Guid.NewGuid(),DateTimeOffset.UtcNow,asOf,events.Count+1,
                new(id,branch,member,0,"payment","PKR",amount,Method:"Cash",Allocations:[allocation]),"payment",[]));
            if(verify) events.Add(new(tenant,Guid.NewGuid(),DateTimeOffset.UtcNow,asOf,events.Count+1,
                new(Guid.NewGuid(),branch,member,0,"verify","PKR",amount,Source:id,Allocations:[allocation]),"verify",
                [new("Collections",amount,0),new("Receivable",0,amount)]));
        }
        var paid=Invoice(100,asOf); Payment(paid,100,true);
        var partial=Invoice(50,asOf.AddDays(2)); Payment(partial,20,true);
        var overdue=Invoice(80,asOf.AddDays(-1));
        var future=Invoice(40,asOf.AddDays(5));
        Payment(future,10,false);

        var report=PaymentAnalyticsBuilder.Build(asOf,events,"PKR");

        Assert.Equal(new InvoiceStatusMetric(1,100,100,0,0),report.Paid);
        Assert.Equal(new InvoiceStatusMetric(1,50,20,0,30),report.PartiallyPaid);
        Assert.Equal(new InvoiceStatusMetric(3,170,20,0,150),report.Unpaid);
        Assert.Equal(new InvoiceStatusMetric(1,80,0,0,80),report.Overdue);
        Assert.Equal(2,report.VerifiedPayments);
        Assert.Equal(1,report.PendingPayments);
        Assert.Equal(120,report.VerifiedPaymentAmount);
        Assert.Equal(10,report.PendingPaymentAmount);
    }

    [Fact]
    public void AttributesHistoricalInvoiceBalancesToStoredPackageVersion()
    {
        var asOf=new DateOnly(2026,12,31); var tenant=Guid.NewGuid(); var branch=Guid.NewGuid(); var member=Guid.NewGuid();
        var period=Guid.NewGuid(); var invoiceId=Guid.NewGuid(); var paymentId=Guid.NewGuid();
        Gymvoryn.Domain.Members.FinancialEvent Invoice(Guid id,decimal amount,Guid? membershipPeriod)
        {
            var command=new Gymvoryn.Domain.Members.FeeCommand(id,branch,member,0,"invoice","PKR",amount,Due:asOf);
            return new(tenant,Guid.NewGuid(),DateTimeOffset.UtcNow,asOf,1,command,"invoice",
                [new("Receivable",amount,0),new("Contract charges",0,amount)],membershipPeriod);
        }
        var allocated=new Gymvoryn.Domain.Members.FeeAllocation(invoiceId,40);
        var payment=new Gymvoryn.Domain.Members.FeeCommand(paymentId,branch,member,0,"payment","PKR",40,
            Method:"Cash",Allocations:[allocated]);
        var verify=new Gymvoryn.Domain.Members.FeeCommand(Guid.NewGuid(),branch,member,0,"verify","PKR",40,
            Source:paymentId,Allocations:[allocated]);
        var events=new[]{Invoice(invoiceId,100,period),Invoice(Guid.NewGuid(),50,null),
            new Gymvoryn.Domain.Members.FinancialEvent(tenant,Guid.NewGuid(),DateTimeOffset.UtcNow,asOf,2,payment,"payment",[]),
            new Gymvoryn.Domain.Members.FinancialEvent(tenant,Guid.NewGuid(),DateTimeOffset.UtcNow,asOf,3,verify,"verify",
                [new("Collections",40,0),new("Receivable",0,40)])};

        var report=PackageInvoicePerformanceBuilder.Build(asOf,events,new Dictionary<Guid,string>{{period,"BASIC@v1"}},"PKR");

        Assert.Equal(new PackageInvoicePerformance("BASIC@v1",1,100,40,0,60),Assert.Single(report,x=>x.PackageVersion=="BASIC@v1"));
        Assert.Equal(new PackageInvoicePerformance("Unattributed historical package",1,50,0,0,50),
            Assert.Single(report,x=>x.PackageVersion=="Unattributed historical package"));
    }

    [Fact]
    public void ForecastsOnlyThirtyDayRenewalExposureAndInvoicesWithActualDueDates()
    {
        var asOf=new DateOnly(2026,12,31);
        var branch=Guid.NewGuid();
        var plan=new Gymvoryn.Domain.Members.MembershipPlanVersion(branch,"BASIC",2,"Basic","terms","month",1,
            125m,20m,"PKR",true,false,true,0,false,0,1440,7);
        Gymvoryn.Domain.Members.MembershipPeriod Period(DateOnly end)=>new(Guid.NewGuid(),plan,
            asOf.AddMonths(-1),end,20m,0m,[]);
        var dueSoon=new Gymvoryn.Domain.Members.FeeCommand(Guid.NewGuid(),branch,Guid.NewGuid(),0,"invoice","PKR",50m,
            Due:asOf.AddDays(7));
        var dueLater=dueSoon with { Operation=Guid.NewGuid(),Due=asOf.AddDays(31),Member=Guid.NewGuid() };
        Gymvoryn.Domain.Members.FinancialEvent Invoice(Gymvoryn.Domain.Members.FeeCommand command)=>new(
            Guid.NewGuid(),Guid.NewGuid(),DateTimeOffset.UtcNow,asOf,1,command,"invoice",[]);
        var report=BusinessForecastBuilder.Build(asOf,
            [(Guid.NewGuid(),Period(asOf.AddDays(7))),(Guid.NewGuid(),Period(asOf.AddDays(30))),
             (Guid.NewGuid(),Period(asOf.AddDays(31)))],
            [Invoice(dueSoon),Invoice(dueLater)],"PKR");

        Assert.Equal(asOf.AddDays(30),report.Through);
        Assert.Equal(2,report.EligibleRenewals);
        Assert.Equal(250m,report.PotentialRenewalAtStoredPlanPrice);
        Assert.Equal(1,report.ScheduledInvoices);
        Assert.Equal(50m,report.ScheduledInvoiceBalance);
        Assert.Equal(0,report.AmbiguousMemberships);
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
        var cash=Assert.Single(summary.AccountMovements,x=>x.Account=="GL/CASH");
        Assert.Equal(0,cash.ExternalDebit);
        Assert.Equal(500,cash.OpeningBalanceNet);
        Assert.Equal(7,cash.InternalTransferNet);
        var bank=Assert.Single(summary.AccountMovements,x=>x.Account=="GL/BANK");
        Assert.Equal(20,bank.ExternalDebit);
        Assert.Equal(5,bank.ExternalCredit);
        Assert.Equal(-7,bank.InternalTransferNet);
    }

    [Fact]
    public void BreaksDownOnlyVerifiedCollectionsByRecordedPaymentMethod()
    {
        var cash=Event("verify",Guid.NewGuid(),[new("Collections",75.25m,0),new("Receivable",0,75.25m)],new(2026,12,1)) with
        {
            Command=Event("verify",Guid.NewGuid(),[],new(2026,12,1)).Command with { Method="Cash" }
        };
        var card=Event("verifyAdvance",Guid.NewGuid(),[new("GL/BANK",20m,0),new("Advance liability",0,20m)],new(2026,12,2)) with
        {
            Command=Event("verifyAdvance",Guid.NewGuid(),[],new(2026,12,2)).Command with { Method="Card" }
        };
        var noMethod=Event("verify",Guid.NewGuid(),[new("Collections",10m,0),new("Receivable",0,10m)],new(2026,12,3));

        var report=FinancialAnalyticsBuilder.Build(new(new(2026,12,1),new(2026,12,31)),[cash,card,noMethod],"PKR");

        Assert.Equal(new PaymentMethodMovement("Card",20m,0m,20m),Assert.Single(report.PaymentMethods,x=>x.Method=="Card"));
        Assert.Equal(new PaymentMethodMovement("Cash",75.25m,0m,75.25m),Assert.Single(report.PaymentMethods,x=>x.Method=="Cash"));
        Assert.DoesNotContain(report.PaymentMethods,x=>x.Method=="");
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

    [Fact]
    public void WritesAnActualXlsxWorkbookWithTypedDatesNumbersAndAccountSheet()
    {
        var range=new AnalyticsRange(new(2026,12,1),new(2026,12,2));
        var summary=AnalyticsBuilder.Build(range,[],[],[],"PKR");
        var finance=FinancialAnalyticsBuilder.Build(range,
            [Event("income",Guid.Empty,[new("GL/BANK",12.50m,0),new("Income/OTHER",0,12.50m)],new(2026,12,1))],"PKR");
        var member=Guid.NewGuid();
        var attendance=AttendanceTimeAnalyticsBuilder.Build(range,[new(Guid.NewGuid(),member,new(2026,12,1),true,6)]);
        var slots=new Gymvoryn.Infrastructure.Identity.ReportSlotAnalytics(true,null,1,
            [new(Guid.NewGuid(),"Morning",false,3,1,1)]);
        var payments=new PaymentAnalytics(new(1,12.5m,12.5m,0,0),new(0,0,0,0,0),new(0,0,0,0,0),
            new(0,0,0,0,0),new(0,0,0,0,0),1,0,0,0,0,12.5m,0,0,0);
        var packagePerformance=new[]{new PackageInvoicePerformance("BASIC@v1",1,100m,80m,0m,20m)};
        var forecast=new BusinessForecast(new(2026,12,2),new(2027,1,1),2,250m,1,50m,0);
        var bytes=Gymvoryn.Infrastructure.Identity.ReportXlsxExporter.Create("=1+1",Guid.NewGuid(),range,"PKR",
            summary,finance,null,attendance,DateTimeOffset.UnixEpoch,slots,payments,true,packagePerformance,true,forecast);

        Assert.StartsWith("PK",System.Text.Encoding.ASCII.GetString(bytes,0,2));
        using var workbook=new ClosedXML.Excel.XLWorkbook(new MemoryStream(bytes));
        Assert.Contains("Summary",workbook.Worksheets.Select(x=>x.Name));
        Assert.Contains("Daily activity",workbook.Worksheets.Select(x=>x.Name));
        Assert.Contains("Account movement",workbook.Worksheets.Select(x=>x.Name));
        Assert.Contains("Attendance heatmap",workbook.Worksheets.Select(x=>x.Name));
        Assert.Contains("Time-slot usage",workbook.Worksheets.Select(x=>x.Name));
        Assert.Contains("Invoices and payments",workbook.Worksheets.Select(x=>x.Name));
        Assert.Contains("Package invoice performance",workbook.Worksheets.Select(x=>x.Name));
        Assert.Contains("30-day exposure",workbook.Worksheets.Select(x=>x.Name));
        var gymName=workbook.Worksheet("Summary").Cell(2,2);
        Assert.Equal("=1+1",gymName.GetString());
        Assert.Equal(ClosedXML.Excel.XLDataType.Text,gymName.DataType);
        Assert.Equal(string.Empty,gymName.FormulaA1);
        Assert.Equal(ClosedXML.Excel.XLDataType.DateTime,workbook.Worksheet("Daily activity").Cell(2,1).DataType);
        Assert.Equal(ClosedXML.Excel.XLDataType.Number,workbook.Worksheet("Daily activity").Cell(2,5).DataType);
        Assert.Equal("GL/BANK",workbook.Worksheet("Account movement").Cell(2,1).GetString());
        Assert.Equal(12.50m,workbook.Worksheet("Account movement").Cell(2,2).GetValue<decimal>());
        Assert.Equal(1,workbook.Worksheet("Attendance heatmap").Cell(32,3).GetValue<int>());
        Assert.Equal("Morning",workbook.Worksheet("Time-slot usage").Cell(6,2).GetString());
        Assert.Equal(ClosedXML.Excel.XLDataType.Number,workbook.Worksheet("Invoices and payments").Cell(2,3).DataType);
        Assert.Equal(ClosedXML.Excel.XLDataType.Number,workbook.Worksheet("Package invoice performance").Cell(2,4).DataType);
        Assert.Equal(250m,workbook.Worksheet("30-day exposure").Cell(4,2).GetValue<decimal>());
        using var unavailable=new ClosedXML.Excel.XLWorkbook(new MemoryStream(
            Gymvoryn.Infrastructure.Identity.ReportXlsxExporter.Create("Gym",Guid.NewGuid(),range,"PKR",
                summary,null,null,null,DateTimeOffset.UnixEpoch,slots,null,false)));
        Assert.False(unavailable.Worksheet("Invoices and payments").Cell(1,2).GetValue<bool>());
    }

    [Fact]
    public void WritesReadableMultipagePdfWithRepeatedHeadingsAndPageNumbers()
    {
        var range = new AnalyticsRange(new(2026, 1, 1), new(2026, 3, 11));
        var daily = Enumerable.Range(0, 70).Select(i => new
        {
            day = range.From.AddDays(i), newMembers = i % 4, confirmedEntries = i % 11,
            uniqueMembers = i % 9, collections = 100m + i, income = 15m, expenses = 35m
        }).ToArray();
        var report = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new
        {
            daily,
            members = new { registered = 22, active = 18, newMembers = 7 },
            attendance = new { confirmedEntries = 310, uniqueVisitors = 28, peakHour = 18 },
            memberships = new { active = 18, frozen = 2, suspended = 1, expired = 3,
                expiringWithin30Days = 4, retentionRateWithin30Days = 75m },
            timeSlots = new { available = true, slots = new[] { new { name = "Morning", assignedMembers = 8 } } },
            finance = new { collections = 7021m, expenses = 2450m, managementOperatingResult = 4571m,
                receivables = new { available = true, current = new { outstanding = 300m },
                    days1To30 = new { outstanding = 100m }, days31To60 = new { outstanding = 50m },
                    days61To90 = new { outstanding = 0m }, over90 = new { outstanding = 0m } } }
        }));
        using (report)
        {
            var bytes = Gymvoryn.Infrastructure.Identity.ReportPdfExporter.Create("Gym Café", "North Branch",
                Guid.NewGuid(), range, "PKR", DateTimeOffset.UnixEpoch, report.RootElement,
                ["branch scope", "custom dates"]);
            Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(bytes, 0, 5));
            using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(bytes), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
            Assert.Equal(3, pdf.PageCount);
            Assert.Equal("Gym Café Business Report", pdf.Info.Title);
            var structure = System.Text.Encoding.Latin1.GetString(bytes);
            Assert.Contains("/FontFile2", structure);
        }
    }

    [Fact]
    public void RejectsPdfInputOverRowAndCancellationLimits()
    {
        var range = new AnalyticsRange(new(2026, 1, 1), new(2026, 12, 31));
        var overLimit = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new
        {
            daily = Enumerable.Range(0, 367).Select(i => new { day = range.From.AddDays(i) }).ToArray()
        }));
        using (overLimit)
            Assert.Throws<InvalidDataException>(() => Gymvoryn.Infrastructure.Identity.ReportPdfExporter.Create(
                "Gym", "Branch", Guid.NewGuid(), range, "PKR", DateTimeOffset.UnixEpoch, overLimit.RootElement));
        using var empty = System.Text.Json.JsonDocument.Parse("{\"daily\":[]}");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => Gymvoryn.Infrastructure.Identity.ReportPdfExporter.Create(
            "Gym", "Branch", Guid.NewGuid(), range, "PKR", DateTimeOffset.UnixEpoch, empty.RootElement,
            cancellationToken: cancelled.Token));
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
