namespace Gymvoryn.Application.Reporting;

public sealed record AnalyticsRange(DateOnly From,DateOnly To)
{
    public int Days
    {
        get
        {
            var days=To.DayNumber-From.DayNumber+1;
            if(From>To || days>366) throw new ArgumentOutOfRangeException(nameof(To));
            return days;
        }
    }
}

public sealed record ReportMetricComparison(decimal Current,decimal Previous,decimal AbsoluteChange,
    decimal? PercentageChange,decimal CurrentDailyAverage,decimal PreviousDailyAverage,
    decimal DailyAverageAbsoluteChange,decimal? DailyAveragePercentageChange);
public sealed record ReportPeriodComparison(bool Available,string Mode,DateOnly CurrentFrom,DateOnly CurrentTo,
    DateOnly? PreviousFrom,DateOnly? PreviousTo,int CurrentDays,int? PreviousDays,bool EqualDuration,
    string? Reason,IReadOnlyDictionary<string,ReportMetricComparison> Metrics);

/// <summary>Resolves equal-length calendar comparisons and computes deltas only for supplied authorized metrics.</summary>
public static class ReportComparisonBuilder
{
    public static (AnalyticsRange? Previous,string? Reason) Resolve(AnalyticsRange current,string mode)
    {
        _=current.Days;
        if(mode=="none") return (null,"comparison_not_requested");
        if(mode is not ("previous-equivalent" or "previous-month" or "previous-year"))
            throw new ArgumentException("Unsupported comparison mode.",nameof(mode));
        try
        {
            var previous=mode switch
            {
                "previous-equivalent" => new AnalyticsRange(current.From.AddDays(-current.Days),current.From.AddDays(-1)),
                "previous-month" => new AnalyticsRange(current.From.AddMonths(-1),current.To.AddMonths(-1)),
                "previous-year" => new AnalyticsRange(current.From.AddYears(-1),current.To.AddYears(-1)),
                _ => throw new ArgumentOutOfRangeException(nameof(mode))
            };
            return (previous,null);
        }
        catch(ArgumentOutOfRangeException) { return (null,"comparison_outside_supported_calendar"); }
    }

    public static ReportPeriodComparison Build(AnalyticsRange current,string mode,
        IReadOnlyDictionary<string,decimal>? currentMetrics,IReadOnlyDictionary<string,decimal>? previousMetrics,
        string? unavailableReason=null)
    {
        var (previous,reason)=Resolve(current,mode);
        if(mode=="none") return new(false,mode,current.From,current.To,null,null,current.Days,null,false,reason,
            new Dictionary<string,ReportMetricComparison>(StringComparer.Ordinal));
        if(previous is null || currentMetrics is null || previousMetrics is null)
            return new(false,mode,current.From,current.To,previous?.From,previous?.To,current.Days,previous?.Days,
                previous?.Days==current.Days,
                unavailableReason??reason??"historical_data_unavailable",
                new Dictionary<string,ReportMetricComparison>(StringComparer.Ordinal));
        var metrics=new Dictionary<string,ReportMetricComparison>(StringComparer.Ordinal);
        var equalDuration=previous.Days==current.Days;
        foreach(var (name,currentValue) in currentMetrics)
        {
            if(!previousMetrics.TryGetValue(name,out var previousValue)) continue;
            var change=currentValue-previousValue;
            var currentDaily=decimal.Round(currentValue/current.Days,4,MidpointRounding.AwayFromZero);
            var previousDaily=decimal.Round(previousValue/previous.Days,4,MidpointRounding.AwayFromZero);
            var dailyChange=currentDaily-previousDaily;
            metrics.Add(name,new(currentValue,previousValue,change,
                !equalDuration || previousValue==0?null:decimal.Round(change*100m/Math.Abs(previousValue),2,MidpointRounding.AwayFromZero),
                currentDaily,previousDaily,dailyChange,previousDaily==0?null:
                    decimal.Round(dailyChange*100m/Math.Abs(previousDaily),2,MidpointRounding.AwayFromZero)));
        }
        if(metrics.Count==0)
            return new(false,mode,current.From,current.To,previous.From,previous.To,current.Days,previous.Days,equalDuration,
                "no_authorized_comparable_metrics",metrics);
        return new(true,mode,current.From,current.To,previous.From,previous.To,current.Days,previous.Days,equalDuration,null,metrics);
    }
}

public sealed record ReportBranchTimeZone(Guid Branch,string? TimeZoneId);
public sealed record BranchReportingWindow(Guid Branch,string TimeZoneId,AnalyticsRange Current,
    AnalyticsRange? Previous,string? ComparisonReason);

/// <summary>Builds branch-local date windows for shared multi-branch reports.</summary>
public static class BranchReportingWindowBuilder
{
    public static IReadOnlyList<BranchReportingWindow> Build(IEnumerable<ReportBranchTimeZone> branchSource,
        string tenantTimeZoneId,DateOnly? from,DateOnly? to,DateTimeOffset now,string comparison,
        Func<DateOnly,(DateOnly From,DateOnly To)>? localRangeResolver=null)
    {
        if(string.IsNullOrWhiteSpace(tenantTimeZoneId)) throw new ArgumentException("Tenant timezone is required.",nameof(tenantTimeZoneId));
        var branches=branchSource.ToArray();
        if(branches.Length is <1 or >32 || branches.Any(x=>x.Branch==Guid.Empty) ||
            branches.Select(x=>x.Branch).Distinct().Count()!=branches.Length)
            throw new ArgumentException("Branch identities must be distinct and bounded.",nameof(branchSource));
        var result=new List<BranchReportingWindow>(branches.Length);
        foreach(var branch in branches.OrderBy(x=>x.Branch))
        {
            var zoneId=string.IsNullOrWhiteSpace(branch.TimeZoneId)?tenantTimeZoneId:branch.TimeZoneId;
            if(!TimeZoneInfo.TryFindSystemTimeZoneById(zoneId,out var zone))
                throw new ArgumentException("A branch timezone is invalid.",nameof(branchSource));
            var today=DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now,zone).DateTime);
            var localRange=from.HasValue||to.HasValue
                ? (from??today.AddDays(-29),to??today)
                : localRangeResolver?.Invoke(today)??(today.AddDays(-29),today);
            var current=new AnalyticsRange(localRange.Item1,localRange.Item2);
            _=current.Days;
            var (previous,reason)=ReportComparisonBuilder.Resolve(current,comparison);
            result.Add(new(branch.Branch,zone.Id,current,previous,reason));
        }
        return result;
    }
}

public sealed record AnalyticsMember(Guid Id,DateOnly Registered,bool Active);
public sealed record AnalyticsVisit(Guid Operation,Guid Member,DateOnly Day,bool ConfirmedEntry,int? LocalHour=null);
public sealed record AttendanceHour(int Hour,int RecordedEntries,int UniqueMembers);
public sealed record AttendanceWeekday(int IsoDay,int RecordedEntries,int UniqueMembers);
public sealed record AttendanceHeatCell(int IsoDay,int Hour,int RecordedEntries,int UniqueMembers);
public sealed record AttendanceTimeAnalytics(int RecordedEntries,int UniqueMembers,int? PeakHour,
    AttendanceHour[] ByHour,AttendanceWeekday[] ByWeekday,AttendanceHeatCell[] ByWeekdayHour);
public sealed record AnalyticsLedger(Guid Operation,DateOnly Day,string Currency,decimal Collections,
    decimal Income,decimal Expenses);
public sealed record FinancialAnalytics(decimal CashReceived,decimal Refunds,decimal NetCollections,
    decimal InvoicedCharges,decimal OtherIncome,decimal OperatingExpenses,decimal ManagementOperatingResult,
    decimal CashInflow,decimal CashOutflow,decimal NetCashMovement,IReadOnlyList<FinancialAccountMovement> AccountMovements,
    IReadOnlyList<PaymentMethodMovement> PaymentMethods);
public sealed record FinancialAccountMovement(string Account,decimal ExternalDebit,decimal ExternalCredit,
    decimal OpeningBalanceNet,decimal InternalTransferNet);
public sealed record PaymentMethodMovement(string Method,decimal Collections,decimal Refunds,decimal NetCollections);
public sealed record ReceivableAgingBucket(int InvoiceCount,decimal Outstanding);
public sealed record ReceivableAging(ReceivableAgingBucket Current,ReceivableAgingBucket Days1To30,
    ReceivableAgingBucket Days31To60,ReceivableAgingBucket Days61To90,ReceivableAgingBucket Over90,
    ReceivableAgingBucket MissingDueDate);
public sealed record InvoiceStatusMetric(int InvoiceCount,decimal Invoiced,decimal Paid,decimal Credited,decimal Outstanding);
public sealed record PaymentAnalytics(InvoiceStatusMetric Paid,InvoiceStatusMetric PartiallyPaid,
    InvoiceStatusMetric Unpaid,InvoiceStatusMetric Overdue,InvoiceStatusMetric Credited,
    int VerifiedPayments,int PendingPayments,int RejectedPayments,int RefundedPayments,int ReversedPayments,
    decimal VerifiedPaymentAmount,decimal PendingPaymentAmount,decimal RefundAmount,decimal AdvanceBalance);
public sealed record PackageInvoicePerformance(string PackageVersion,int InvoiceCount,decimal Invoiced,
    decimal AllocatedPayments,decimal Credits,decimal Outstanding);
public sealed record BusinessForecast(DateOnly AsOf,DateOnly Through,int EligibleRenewals,
    decimal PotentialRenewalAtStoredPlanPrice,int ScheduledInvoices,decimal ScheduledInvoiceBalance,
    int AmbiguousMemberships);
public sealed record AnalyticsDay(DateOnly Day,int NewMembers,int ConfirmedEntries,int UniqueMembers,
    decimal Collections,decimal Income,decimal Expenses);
public sealed record BusinessAnalytics(int Registered,int Active,int NewMembers,int ConfirmedEntries,
    int UniqueVisitors,decimal Collections,decimal Income,decimal Expenses,AnalyticsDay[] Daily);
public sealed record AnalyticsMembership(string Status,string Plan,DateOnly? Start=null,DateOnly? End=null,int Version=1,Guid? Member=null);
public sealed record AnalyticsMembershipChange(DateOnly Day,string Action,Guid? Member=null,DateOnly? Start=null);
public sealed record MembershipAnalytics(int Active,int Frozen,int Suspended,int Expired,int Scheduled,int Cancelled,
    int Assignments,int Renewals,int ExpiringWithin7Days,int ExpiringWithin15Days,int ExpiringWithin30Days,
    IReadOnlyDictionary<string,int> ActiveByPlan,IReadOnlyDictionary<string,int> ActiveByPackageVersion,
    int RetentionEligibleMembers,int RetainedWithin30Days,int NotRenewedWithin30Days,decimal? RetentionRateWithin30Days);

/// <summary>Aggregates already-authorized, branch-scoped facts without exposing member identifiers.</summary>
public static class AnalyticsBuilder
{
    public static BusinessAnalytics Build(AnalyticsRange range,IEnumerable<AnalyticsMember> members,
        IEnumerable<AnalyticsVisit> visits,IEnumerable<AnalyticsLedger> ledger,string currency)
    {
        var days=range.Days;
        if(currency is not {Length:3} || !currency.All(char.IsAsciiLetterUpper))
            throw new ArgumentException("Currency must be an uppercase ISO code.",nameof(currency));
        var memberRows=members.ToArray();
        if(memberRows.Any(x=>x.Id==Guid.Empty) || memberRows.Select(x=>x.Id).Distinct().Count()!=memberRows.Length)
            throw new InvalidDataException("Duplicate or invalid member identity.");
        var windowMembers=memberRows.Where(x=>x.Registered>=range.From && x.Registered<=range.To).ToArray();

        var visitRows=visits.ToArray();
        if(visitRows.Any(x=>x.Operation==Guid.Empty || x.Member==Guid.Empty) ||
            visitRows.Select(x=>x.Operation).Distinct().Count()!=visitRows.Length)
            throw new InvalidDataException("Duplicate or invalid attendance identity.");
        var entries=visitRows.Where(x=>x.ConfirmedEntry && x.Day>=range.From && x.Day<=range.To).ToArray();

        var ledgerRows=ledger.Where(x=>x.Currency==currency && x.Day>=range.From && x.Day<=range.To).ToArray();
        if(ledgerRows.Any(x=>x.Operation==Guid.Empty || Math.Abs(x.Collections)>1_000_000_000_000m ||
            Math.Abs(x.Income)>1_000_000_000_000m || Math.Abs(x.Expenses)>1_000_000_000_000m) ||
            ledgerRows.Select(x=>x.Operation).Distinct().Count()!=ledgerRows.Length)
            throw new InvalidDataException("Duplicate or invalid financial identity.");

        var registrationsByDay=windowMembers.GroupBy(x=>x.Registered).ToDictionary(x=>x.Key,x=>x.Count());
        var entriesByDay=entries.GroupBy(x=>x.Day).ToDictionary(x=>x.Key,x=>x.ToArray());
        var ledgerByDay=ledgerRows.GroupBy(x=>x.Day).ToDictionary(x=>x.Key,x=>x.ToArray());

        var daily=Enumerable.Range(0,days).Select(i=>range.From.AddDays(i)).Select(day=>
        {
            var dayEntries=entriesByDay.GetValueOrDefault(day,[]);
            var money=ledgerByDay.GetValueOrDefault(day,[]);
            return new AnalyticsDay(day,registrationsByDay.GetValueOrDefault(day),dayEntries.Length,dayEntries.Select(x=>x.Member).Distinct().Count(),
                money.Sum(x=>x.Collections),money.Sum(x=>x.Income),money.Sum(x=>x.Expenses));
        }).ToArray();
        return new(memberRows.Length,memberRows.Count(x=>x.Active),windowMembers.Length,entries.Length,
            entries.Select(x=>x.Member).Distinct().Count(),ledgerRows.Sum(x=>x.Collections),ledgerRows.Sum(x=>x.Income),
            ledgerRows.Sum(x=>x.Expenses),daily);
    }
}

public static class AttendanceTimeAnalyticsBuilder
{
    public static AttendanceTimeAnalytics Build(AnalyticsRange range,IEnumerable<AnalyticsVisit> source)
    {
        _=range.Days;
        var rows=source.Where(x=>x.ConfirmedEntry && x.Day>=range.From && x.Day<=range.To).ToArray();
        if(rows.Any(x=>x.Operation==Guid.Empty || x.Member==Guid.Empty || x.LocalHour is <0 or >23) ||
            rows.Select(x=>x.Operation).Distinct().Count()!=rows.Length)
            throw new InvalidDataException("Duplicate or invalid attendance time fact.");
        var timed=rows.Where(x=>x.LocalHour.HasValue).ToArray();
        var observedHours=timed.GroupBy(x=>x.LocalHour!.Value)
            .ToDictionary(g=>g.Key,g=>new AttendanceHour(g.Key,g.Count(),g.Select(x=>x.Member).Distinct().Count()));
        var observedWeekdays=rows.GroupBy(x=>((int)x.Day.DayOfWeek+6)%7+1)
            .ToDictionary(g=>g.Key,g=>new AttendanceWeekday(g.Key,g.Count(),g.Select(x=>x.Member).Distinct().Count()));
        var observedHeat=timed.GroupBy(x=>(IsoDay:((int)x.Day.DayOfWeek+6)%7+1,Hour:x.LocalHour!.Value))
            .ToDictionary(g=>g.Key,g=>new AttendanceHeatCell(g.Key.IsoDay,g.Key.Hour,g.Count(),g.Select(x=>x.Member).Distinct().Count()));

        // Reporting axes stay stable even when a period has no observation in some
        // hour/day. Charts and exports therefore keep a consistent shape.
        var byHour=Enumerable.Range(0,24).Select(hour=>observedHours.GetValueOrDefault(hour)
            ??new AttendanceHour(hour,0,0)).ToArray();
        var byWeekday=Enumerable.Range(1,7).Select(day=>observedWeekdays.GetValueOrDefault(day)
            ??new AttendanceWeekday(day,0,0)).ToArray();
        var heat=(from day in Enumerable.Range(1,7)
                  from hour in Enumerable.Range(0,24)
                  select observedHeat.GetValueOrDefault((day,hour))??new AttendanceHeatCell(day,hour,0,0)).ToArray();
        int? peak=timed.Length==0?null:byHour.OrderByDescending(x=>x.RecordedEntries).ThenBy(x=>x.Hour).First().Hour;
        return new(rows.Length,rows.Select(x=>x.Member).Distinct().Count(),peak,byHour,byWeekday,heat);
    }
}

public static class MembershipAnalyticsBuilder
{
    public static MembershipAnalytics Build(AnalyticsRange range,
        IEnumerable<AnalyticsMembership> memberships,IEnumerable<AnalyticsMembershipChange> changes)
    {
        _=range.Days;
        var periods=memberships.ToArray();
        if(periods.Any(x=>x.Status is not ("Active" or "Frozen" or "Suspended" or "Expired" or "Scheduled" or "Cancelled") ||
            string.IsNullOrWhiteSpace(x.Plan) || x.Plan.Length>24 || x.Version<1)) throw new InvalidDataException("Invalid membership analytics fact.");
        var actions=changes.Where(x=>x.Day>=range.From && x.Day<=range.To && (x.Action is "assign" or "renew")).ToArray();
        var active=periods.Where(x=>x.Status=="Active").ToArray();
        int Expiring(int days)=>active.Count(x=>x.End is { } end && end.DayNumber-range.To.DayNumber>0 &&
            end.DayNumber-range.To.DayNumber<=days);
        var planCounts=active.GroupBy(x=>x.Plan,StringComparer.Ordinal)
            .ToDictionary(x=>x.Key,x=>x.Count(),StringComparer.Ordinal);
        var versionCounts=active.GroupBy(x=>$"{x.Plan}@v{x.Version}",StringComparer.Ordinal)
            .ToDictionary(x=>x.Key,x=>x.Count(),StringComparer.Ordinal);
        var observedThrough=DateOnly.FromDayNumber(Math.Max(0,range.To.DayNumber-30));
        var cohort=periods.Where(x=>x.Status=="Expired" && x.Member.HasValue && x.End is { } end &&
                end>=range.From && end<=observedThrough)
            .GroupBy(x=>x.Member!.Value).Select(g=>g.OrderByDescending(x=>x.End).First()).ToArray();
        var retained=cohort.Count(period=>changes.Any(change=>change.Action=="renew" && change.Member==period.Member &&
            period.End is { } expiry && change.Start is { } start && start>=expiry && start<=expiry.AddDays(30)));
        decimal? retentionRate=cohort.Length==0?null:decimal.Round(retained*100m/cohort.Length,2,MidpointRounding.AwayFromZero);
        return new(periods.Count(x=>x.Status=="Active"),periods.Count(x=>x.Status=="Frozen"),
            periods.Count(x=>x.Status=="Suspended"),periods.Count(x=>x.Status=="Expired"),
            periods.Count(x=>x.Status=="Scheduled"),periods.Count(x=>x.Status=="Cancelled"),
            actions.Count(x=>x.Action=="assign"),actions.Count(x=>x.Action=="renew"),
            Expiring(7),Expiring(15),Expiring(30),planCounts,versionCounts,cohort.Length,retained,cohort.Length-retained,retentionRate);
    }
}

/// <summary>
/// Produces management reporting values from balanced, already-authorized journal events.
/// Collections, billed charges, other income and expenses remain separate measures.
/// </summary>
public static class FinancialAnalyticsBuilder
{
    public static FinancialAnalytics Build(AnalyticsRange range,IEnumerable<Gymvoryn.Domain.Members.FinancialEvent> source,string currency)
    {
        _=range.Days;
        if(currency is not {Length:3} || !currency.All(char.IsAsciiLetterUpper))
            throw new ArgumentException("Currency must be an uppercase ISO code.",nameof(currency));
        var rows=source.Where(x=>x.Command.Currency==currency && x.Day>=range.From && x.Day<=range.To).ToArray();
        if(rows.Any(x=>x.Command.Operation==Guid.Empty || x.Journal==null ||
            x.Journal.Any(j=>j.Debit<0 || j.Credit<0) || x.Journal.Sum(j=>j.Debit)!=x.Journal.Sum(j=>j.Credit)) ||
            rows.Select(x=>x.Command.Operation).Distinct().Count()!=rows.Length)
            throw new InvalidDataException("Duplicate or unbalanced financial report event.");

        decimal cashReceived=0,refunds=0;
        foreach(var row in rows)
        {
            var assetDelta=row.Journal.Where(j=>j.Account=="Collections" || j.Account.StartsWith("GL/",StringComparison.Ordinal))
                .Sum(j=>j.Debit-j.Credit);
            if(row.Command.Action is "verify" or "verifyAdvance") cashReceived+=assetDelta;
            else if(row.Command.Member!=Guid.Empty && (row.Command.Action is "refund" or "reverse")) refunds+=-assetDelta;
        }
        var billed=rows.SelectMany(x=>x.Journal).Where(x=>x.Account=="Contract charges").Sum(x=>x.Credit-x.Debit);
        var income=rows.SelectMany(x=>x.Journal).Where(x=>x.Account.StartsWith("Income/",StringComparison.Ordinal)).Sum(x=>x.Credit-x.Debit);
        var expenses=rows.SelectMany(x=>x.Journal).Where(x=>x.Account.StartsWith("Expense/",StringComparison.Ordinal)).Sum(x=>x.Debit-x.Credit);
        var cashIn=rows.Where(x=>x.Command.Action is not ("opening" or "transfer"))
            .SelectMany(x=>x.Journal).Where(x=>x.Account=="Collections" || x.Account.StartsWith("GL/",StringComparison.Ordinal))
            .Sum(x=>x.Debit);
        var cashOut=rows.Where(x=>x.Command.Action is not ("opening" or "transfer"))
            .SelectMany(x=>x.Journal).Where(x=>x.Account=="Collections" || x.Account.StartsWith("GL/",StringComparison.Ordinal))
            .Sum(x=>x.Credit);
        var accountMovements=rows.SelectMany(row=>row.Journal.Select(entry=>(row.Command.Action,Entry:entry)))
            .GroupBy(x=>x.Entry.Account,StringComparer.Ordinal).Select(group=>new FinancialAccountMovement(group.Key,
                group.Where(x=>x.Action is not ("opening" or "transfer")).Sum(x=>x.Entry.Debit),
                group.Where(x=>x.Action is not ("opening" or "transfer")).Sum(x=>x.Entry.Credit),
                group.Where(x=>x.Action=="opening").Sum(x=>x.Entry.Debit-x.Entry.Credit),
                group.Where(x=>x.Action=="transfer").Sum(x=>x.Entry.Debit-x.Entry.Credit)))
            .OrderBy(x=>x.Account,StringComparer.Ordinal).ToArray();
        var paymentMethods=rows.Where(x=>x.Command.Action is "verify" or "verifyAdvance" or "refund" or "reverse")
            .Where(x=>!string.IsNullOrWhiteSpace(x.Command.Method))
            .GroupBy(x=>x.Command.Method!.Trim(),StringComparer.OrdinalIgnoreCase)
            .Select(group=>
            {
                var collected=group.Where(x=>x.Command.Action is "verify" or "verifyAdvance").Sum(x=>
                    x.Journal.Where(j=>j.Account=="Collections" || j.Account.StartsWith("GL/",StringComparison.Ordinal))
                        .Sum(j=>j.Debit-j.Credit));
                var returned=group.Where(x=>x.Command.Action is "refund" or "reverse").Sum(x=>
                    -x.Journal.Where(j=>j.Account=="Collections" || j.Account.StartsWith("GL/",StringComparison.Ordinal))
                        .Sum(j=>j.Debit-j.Credit));
                return new PaymentMethodMovement(group.Key,collected,returned,collected-returned);
            }).OrderBy(x=>x.Method,StringComparer.OrdinalIgnoreCase).ToArray();
        return new(cashReceived,refunds,cashReceived-refunds,billed,income,expenses,billed+income-expenses,
            cashIn,cashOut,cashIn-cashOut,accountMovements,paymentMethods);
    }
}

public static class ReceivableAgingBuilder
{
    public static ReceivableAging Build(DateOnly asOf,IEnumerable<Gymvoryn.Domain.Members.FinancialEvent> source,string currency)
    {
        if(currency is not {Length:3} || !currency.All(char.IsAsciiLetterUpper))
            throw new ArgumentException("Currency must be an uppercase ISO code.",nameof(currency));
        var events=source.Where(x=>x.Command.Member!=Guid.Empty && x.Command.Currency==currency && x.Day<=asOf).ToArray();
        if(events.Any(x=>x.Command.Operation==Guid.Empty) || events.Select(x=>x.Command.Operation).Distinct().Count()!=events.Length)
            throw new InvalidDataException("Duplicate or invalid receivable source identity.");
        var classified=new List<(int? Age,decimal Amount)>();
        foreach(var group in events.GroupBy(x=>(x.Tenant,x.Command.Branch,x.Command.Member)))
        {
            var invoices=new Gymvoryn.Domain.Members.MemberLedger(group).Invoices(asOf);
            foreach(var invoice in invoices.Where(x=>x.Outstanding>0))
            {
                var due=invoice.Document.Command.Due;
                classified.Add((due is null?null:asOf.DayNumber-due.Value.DayNumber,invoice.Outstanding));
            }
        }
        ReceivableAgingBucket Bucket(Func<int?,bool> test)
        {
            var rows=classified.Where(x=>test(x.Age)).ToArray();
            return new(rows.Length,rows.Sum(x=>x.Amount));
        }
        return new(Bucket(x=>x is <=0),Bucket(x=>x is >=1 and <=30),
            Bucket(x=>x is >=31 and <=60),Bucket(x=>x is >=61 and <=90),
            Bucket(x=>x is >90),Bucket(x=>x is null));
    }
}

/// <summary>Builds privacy-preserving payment and invoice totals from the existing per-member ledger rules.</summary>
public static class PaymentAnalyticsBuilder
{
    public static PaymentAnalytics Build(DateOnly asOf,IEnumerable<Gymvoryn.Domain.Members.FinancialEvent> source,string currency)
    {
        if(currency is not {Length:3} || !currency.All(char.IsAsciiLetterUpper))
            throw new ArgumentException("Currency must be an uppercase ISO code.",nameof(currency));
        var events=source.Where(x=>x.Command.Member!=Guid.Empty && x.Command.Currency==currency && x.Day<=asOf).ToArray();
        if(events.Any(x=>x.Command.Operation==Guid.Empty) || events.Select(x=>(x.Tenant,x.Command.Branch,x.Command.Member,x.Command.Operation)).Distinct().Count()!=events.Length)
            throw new InvalidDataException("Duplicate or invalid payment analytics identity.");
        var ledgers=events.GroupBy(x=>(x.Tenant,x.Command.Branch,x.Command.Member))
            .Select(g=>new Gymvoryn.Domain.Members.MemberLedger(g)).ToArray();
        var invoices=ledgers.SelectMany(x=>x.Invoices(asOf)).ToArray();
        var payments=ledgers.SelectMany(x=>x.Payments()).ToArray();
        InvoiceStatusMetric Metric(Func<Gymvoryn.Domain.Members.InvoiceBalance,bool> include)
        {
            var rows=invoices.Where(include).ToArray();
            return new(rows.Length,rows.Sum(x=>x.Document.Command.Amount),rows.Sum(x=>x.Paid),
                rows.Sum(x=>x.Credited),rows.Sum(x=>x.Outstanding));
        }
        var refundAmount=payments.Sum(x=>x.Refunded);
        return new(Metric(x=>x.Status=="Paid"),Metric(x=>x.Status=="PartiallyPaid"),
            Metric(x=>x.Status is "Issued" or "PartiallyPaid" or "Overdue"),Metric(x=>x.Status=="Overdue"),
            Metric(x=>x.Status=="Credited"),payments.Count(x=>x.Status=="Verified"),
            payments.Count(x=>x.Status=="Pending"),payments.Count(x=>x.Status=="Rejected"),
            payments.Count(x=>x.Status=="Refunded"),payments.Count(x=>x.Status=="Reversed"),
            payments.Where(x=>x.Status is "Verified" or "Refunded" or "Reversed").Sum(x=>x.Document.Command.Amount-x.Refunded),
            payments.Where(x=>x.Status=="Pending").Sum(x=>x.Document.Command.Amount),refundAmount,
            payments.Sum(x=>x.Advance));
    }
}

/// <summary>Attributes historical invoice balances using the membership plan version stored on each period.</summary>
public static class PackageInvoicePerformanceBuilder
{
    public static IReadOnlyList<PackageInvoicePerformance> Build(DateOnly asOf,
        IEnumerable<Gymvoryn.Domain.Members.FinancialEvent> source,
        IReadOnlyDictionary<Guid,string> historicalPeriods,string currency)
    {
        if(currency is not {Length:3} || !currency.All(char.IsAsciiLetterUpper))
            throw new ArgumentException("Currency must be an uppercase ISO code.",nameof(currency));
        var events=source.Where(x=>x.Command.Member!=Guid.Empty && x.Command.Currency==currency && x.Day<=asOf).ToArray();
        if(events.Any(x=>x.Command.Operation==Guid.Empty) || events.Select(x=>(x.Tenant,x.Command.Branch,x.Command.Member,x.Command.Operation)).Distinct().Count()!=events.Length)
            throw new InvalidDataException("Duplicate or invalid package invoice identity.");
        var balances=events.GroupBy(x=>(x.Tenant,x.Command.Branch,x.Command.Member))
            .SelectMany(g=>new Gymvoryn.Domain.Members.MemberLedger(g).Invoices(asOf))
            .GroupBy(x=>x.Document.Period is { } period && historicalPeriods.TryGetValue(period,out var key)
                ?key:"Unattributed historical package");
        return balances.Select(g=>new PackageInvoicePerformance(g.Key,g.Count(),
            g.Sum(x=>x.Document.Command.Amount),g.Sum(x=>x.Paid),g.Sum(x=>x.Credited),g.Sum(x=>x.Outstanding)))
            .OrderBy(x=>x.PackageVersion,StringComparer.Ordinal).ToArray();
    }
}

/// <summary>Produces transparent 30-day exposure indicators from actual terms and invoice due dates.</summary>
public static class BusinessForecastBuilder
{
    public static BusinessForecast Build(DateOnly asOf,IEnumerable<(Guid Member,Gymvoryn.Domain.Members.MembershipPeriod Period)> periods,
        IEnumerable<Gymvoryn.Domain.Members.FinancialEvent> source,string currency)
    {
        if(currency is not {Length:3} || !currency.All(char.IsAsciiLetterUpper))
            throw new ArgumentException("Currency must be an uppercase ISO code.",nameof(currency));
        var through=asOf.AddDays(30);
        var current=periods.Where(x=>x.Member!=Guid.Empty && x.Period.Status(asOf)=="Active")
            .GroupBy(x=>x.Member).ToArray();
        bool InRenewalWindow(Gymvoryn.Domain.Members.MembershipPeriod period)=>
            period.Plan.Renewable && period.End>asOf && period.End<=through;
        var unambiguous=current.Where(x=>x.Count()==1).Select(x=>x.Single().Period)
            .Where(InRenewalWindow).ToArray();
        var ambiguous=current.Count(x=>x.Count()>1 && x.Any(term=>InRenewalWindow(term.Period)));
        var events=source.Where(x=>x.Command.Member!=Guid.Empty && x.Command.Currency==currency && x.Day<=asOf).ToArray();
        if(events.Any(x=>x.Command.Operation==Guid.Empty) || events.Select(x=>(x.Tenant,x.Command.Branch,x.Command.Member,x.Command.Operation)).Distinct().Count()!=events.Length)
            throw new InvalidDataException("Duplicate or invalid forecast source identity.");
        var ledgers=events.GroupBy(x=>(x.Tenant,x.Command.Branch,x.Command.Member))
            .Select(g=>new Gymvoryn.Domain.Members.MemberLedger(g)).ToArray();
        var scheduled=ledgers.SelectMany(x=>x.Invoices(asOf))
            .Where(x=>x.Outstanding>0 && x.Document.Command.Due is { } due && due>asOf && due<=through).ToArray();
        return new(asOf,through,unambiguous.Length,unambiguous.Sum(x=>x.Plan.Price),scheduled.Length,
            scheduled.Sum(x=>x.Outstanding),ambiguous);
    }
}

public sealed record VisitLimitPolicyFact(Guid Member,int? Daily,int? Weekly,int? Monthly);
public sealed record VisitLimitVisitFact(Guid Operation,Guid Member,DateOnly Day);
public sealed record VisitLimitUtilization(bool Available,string? Reason,int ConfiguredMembers,int UncappedMembers,
    decimal? DailyPercent,decimal? WeeklyPercent,decimal? MonthlyPercent);

/// <summary>Compares observed, deduplicated visit records with configured policy capacity; it is not occupancy.</summary>
public static class VisitLimitUtilizationBuilder
{
    public static VisitLimitUtilization Build(AnalyticsRange range,IEnumerable<VisitLimitPolicyFact> policySource,
        IEnumerable<VisitLimitVisitFact> visitSource,bool historyComplete=true)
    {
        if(range.To<range.From || range.To.DayNumber-range.From.DayNumber>=366)
            throw new ArgumentException("Report range must be bounded to less than one year.",nameof(range));
        var policies=policySource.ToArray();
        if(policies.Any(x=>x.Member==Guid.Empty || x.Daily is <=0 || x.Weekly is <=0 || x.Monthly is <=0) ||
            policies.Select(x=>x.Member).Distinct().Count()!=policies.Length)
            throw new InvalidDataException("Visit-limit policy identities are invalid or duplicated.");
        if(!historyComplete) return new(false,"visit_history_limit",policies.Length,policies.Count(x=>x.Daily is null&&x.Weekly is null&&x.Monthly is null),null,null,null);
        var membership=policies.ToDictionary(x=>x.Member);
        var visits=visitSource.Where(x=>x.Operation!=Guid.Empty && membership.ContainsKey(x.Member) && x.Day>=range.From && x.Day<=range.To)
            .DistinctBy(x=>x.Operation).ToArray();
        var days=range.To.DayNumber-range.From.DayNumber+1;
        // Count every local calendar bucket intersecting the inclusive report
        // window. A partial first/last week or month still consumes that bucket.
        var firstMonday=range.From.AddDays(-((int)range.From.DayOfWeek+6)%7);
        var lastMonday=range.To.AddDays(-((int)range.To.DayOfWeek+6)%7);
        var weeks=(lastMonday.DayNumber-firstMonday.DayNumber)/7+1;
        var months=(range.To.Year-range.From.Year)*12+range.To.Month-range.From.Month+1;
        decimal? Ratio(int? cap,int periods)
        {
            var capped=policies.Where(x=>cap switch { 1=>x.Daily,2=>x.Weekly,_=>x.Monthly } is not null).ToArray();
            if(capped.Length==0) return null;
            var limits=capped.ToDictionary(x=>x.Member,x=>cap switch { 1=>x.Daily!.Value,2=>x.Weekly!.Value,_=>x.Monthly!.Value });
            var numerator=visits.Where(x=>limits.ContainsKey(x.Member)).GroupBy(x=>x.Member).Sum(x=>(decimal)x.Count());
            var denominator=limits.Values.Sum(x=>(decimal)x)*periods;
            return denominator==0?null:decimal.Round(numerator*100m/denominator,2,MidpointRounding.AwayFromZero);
        }
        return new(true,null,policies.Length,policies.Count(x=>x.Daily is null&&x.Weekly is null&&x.Monthly is null),
            Ratio(1,days),Ratio(2,weeks),Ratio(3,months));
    }
}
