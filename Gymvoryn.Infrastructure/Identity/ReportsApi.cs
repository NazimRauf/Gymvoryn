using Gymvoryn.Application.Reporting;
using Gymvoryn.Devices.Core;
using Gymvoryn.Domain.Members;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Gymvoryn.Infrastructure.Identity;

internal static partial class MemberApi
{
    private sealed record ReportMember(Guid Id,DateOnly Registered,bool Active);
    private sealed record BranchMemberAggregate(Guid Branch,int Registered,int Active,int NewMembers);
    private sealed record ReportSlotPolicyRow(Guid Controller,DateTimeOffset Recorded,string Data,long Revision);
    private sealed record BranchReportRow(Guid Branch,int? Registered,int? Active,int? NewMembers,
        int? ConfirmedEntries,int? UniqueVisitMembers,decimal? Collections,decimal? InvoicedCharges,
        decimal? OtherIncome,decimal? OperatingExpenses,decimal? ManagementOperatingResult);
    private static void MapReports(WebApplication app)
    {
        MapSavedReportPreferences(app);
        MapScheduledReportRuns(app);
        app.MapGet("/api/v1/gym/reports", (Guid branch,DateOnly? from,DateOnly? to,string currency,bool? export,string? format,string? comparison,
            IdentityStore store,RequestIdentity user,TimeProvider clock,CancellationToken ct)=>
            Run<IResult>(store,user,clock,false,async(w,p,allowed)=>
            {
                if(!allowed.Contains(branch) || !p.Permissions.Contains("reports.view") ||
                    export==true && !p.Permissions.Contains("reports.export")) throw new AccessDenied();
                if(currency is not {Length:3} || !currency.All(char.IsAsciiLetterUpper)) throw new InvalidInput();
                if(format is not null && format is not ("csv" or "xlsx" or "pdf")) throw new InvalidInput();
                comparison ??= "none";
                if(comparison is not ("none" or "previous-equivalent" or "previous-month" or "previous-year"))
                    throw new InvalidInput();
                var zoneId=await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_TimeZoneId" AS "Value" FROM public."Tenants" """).SingleAsync(ct);
                var zone=TimeZoneInfo.FindSystemTimeZoneById(zoneId);
                var today=DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(),zone).DateTime);
                var start=from??today.AddDays(-29);
                var end=to??today;
                if(start>end || end.DayNumber-start.DayNumber>=366) throw new InvalidInput();
                var window=new AnalyticsRange(start,end);
                var (previousWindow,comparisonReason)=ReportComparisonBuilder.Resolve(window,comparison);
                var sourceStart=previousWindow is { } previous && previous.From<start?previous.From:start;
                var hasMembers=p.Permissions.Contains("members.view");
                var hasMemberships=p.Permissions.Contains("memberships.view");
                var hasAttendance=p.Permissions.Contains("attendance.view");
                var hasFinance=p.Permissions.Contains("finance.reports");
                var memberRows=hasMembers?await w.Db.Database.SqlQuery<ReportMember>($"""
                    SELECT id AS "Id",registered AS "Registered",(status={(int)MemberStatus.Active}) AS "Active"
                    FROM public.members WHERE tenant={w.Scope} AND branch={branch}
                    """).ToArrayAsync(ct):[];
                var members=memberRows.Select(x=>new AnalyticsMember(x.Id,x.Registered,x.Active)).ToArray();

                var termEvents=hasMemberships?(await Events(w,branch).ToArrayAsync(ct)).Select(x=>x.Decode()).ToArray():[];
                var latestTerms=termEvents.Where(x=>x.Term!=null).GroupBy(x=>x.Term!.Id).Select(x=>x.Last()).ToArray();
                var membershipReport=hasMemberships?MembershipAnalyticsBuilder.Build(window,
                    latestTerms.Select(x=>new AnalyticsMembership(x.Term!.Status(end),x.Term.Plan.Code,x.Term.Start,x.Term.End,x.Term.Plan.Version,x.Member)),
                    termEvents.Where(x=>x.Action is "assign" or "renew").Select(x=>new AnalyticsMembershipChange(
                        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(x.At,zone).DateTime),x.Action,x.Member,x.Term?.Start))):null;

                var activityRows=hasAttendance?await Activities(w).Where(x=>x.Branch==branch && x.Kind=="in" && x.Day>=sourceStart && x.Day<=end)
                    .ToArrayAsync(ct):[];
                var operationIds=activityRows.Select(x=>x.Operation).ToArray();
                var corrected=operationIds.Length==0?[]:await w.Db.Database.SqlQuery<Guid>($"""
                    SELECT target AS "Value" FROM public.device_activity
                    WHERE tenant={w.Scope} AND branch={branch} AND kind='correct' AND target=ANY({operationIds})
                    """).ToArrayAsync(ct);
                var correctionIds=corrected.ToHashSet();
                var activityFacts=activityRows.Select(x=>x.Decode()).ToArray();
                var visits=activityFacts.Select(x=>new AnalyticsVisit(x.Input.Operation,
                    x.Input.Member??Guid.Empty,x.Day,x.Status is not ("Denied" or "Reentry") && !correctionIds.Contains(x.Input.Operation),
                    TimeZoneInfo.ConvertTime(x.At,zone).Hour)).ToArray();
                var attendanceTime=hasAttendance?AttendanceTimeAnalyticsBuilder.Build(window,visits):null;
                ReportSlotAnalytics slotAnalytics=new(false,hasAttendance?"device_permission_missing":"attendance_permission_missing",
                    0,[]);
                if(hasAttendance && p.Permissions.Contains("devices.view"))
                {
                    const int slotHistoryLimit=5000;
                    var startUtc=new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(start.ToDateTime(TimeOnly.MinValue),zone));
                    var endUtc=new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(end.AddDays(1).ToDateTime(TimeOnly.MinValue),zone));
                    var before=await w.Db.Database.SqlQuery<ReportSlotPolicyRow>($"""
                        SELECT DISTINCT ON(controller) controller AS "Controller",recorded AS "Recorded",
                            body::text AS "Data",revision AS "Revision" FROM public.access_journal
                        WHERE tenant={w.Scope} AND branch={branch} AND kind='policy' AND recorded<{startUtc}
                        ORDER BY controller,version DESC LIMIT {slotHistoryLimit+1}
                        """).ToArrayAsync(ct);
                    var changes=await w.Db.Database.SqlQuery<ReportSlotPolicyRow>($"""
                        SELECT controller AS "Controller",recorded AS "Recorded",body::text AS "Data",
                            revision AS "Revision" FROM public.access_journal
                        WHERE tenant={w.Scope} AND branch={branch} AND kind='policy'
                          AND recorded>={startUtc} AND recorded<{endUtc} ORDER BY revision LIMIT {slotHistoryLimit+1}
                        """).ToArrayAsync(ct);
                    var complete=before.Length<=slotHistoryLimit && changes.Length<=slotHistoryLimit &&
                        before.Length+changes.Length<=slotHistoryLimit;
                    var snapshots=new List<ReportSlotSnapshot>();
                    if(complete)
                    {
                        foreach(var row in before.Concat(changes))
                        {
                            AccessPlan? plan;
                            try { plan=JsonSerializer.Deserialize<AccessPlan>(row.Data,Json); }
                            catch(JsonException) { complete=false; break; }
                            if(plan is null) { complete=false; break; }
                            var allDoors=plan.Doors.Select(d=>d.Number).ToHashSet();
                            var unresolved=plan.Groups.Any(g=>g.Enabled && !g.Revoked && (g.Member.HasValue || g.Package is not null) &&
                                (g.Mode is "restrict" or "inherit" || g.Member.HasValue && g.Mode!="add" ||
                                 g.Windows.Length>0 && g.SlotIds is not {Length:>0} ||
                                 g.Package is not null && (g.PackageVersion is null || !hasMemberships) ||
                                 g.Doors is not {Length:>0} || !allDoors.IsSubsetOf(g.Doors)));
                            var assignments=plan.Groups.Where(g=>g.Member.HasValue && g.Enabled && !g.Revoked &&
                                    g.Mode=="add" && g.SlotIds is {Length:>0})
                                .SelectMany(g=>g.SlotIds!.Select(id=>(Group:g,Slot:plan.Slots?.FirstOrDefault(s=>s.Id==id))))
                                .Where(x=>x.Slot is not null)
                                .Select(x=>new ReportSlotAssignment(x.Group.Member!.Value,x.Slot!,x.Group.From,x.Group.Until,x.Group.Holidays??[]))
                                .ToArray();
                            var packageAssignments=plan.Groups.Where(g=>g.Package is not null && g.PackageVersion.HasValue &&
                                    g.Enabled && !g.Revoked && g.Mode=="add" && g.SlotIds is {Length:>0})
                                .SelectMany(g=>g.SlotIds!.Select(id=>(Group:g,Slot:plan.Slots?.FirstOrDefault(s=>s.Id==id))))
                                .Where(x=>x.Slot is not null)
                                .Select(x=>new ReportSlotPackageAssignment(x.Group.Package!,x.Group.PackageVersion!.Value,
                                    x.Slot!,x.Group.From,x.Group.Until,x.Group.Holidays??[])).ToArray();
                            snapshots.Add(new(row.Controller,row.Revision,row.Recorded,assignments,unresolved,packageAssignments));
                        }
                    }
                    var slotVisits=activityFacts.Where(x=>x.Day>=start).Select(x=>
                    {
                        var local=TimeZoneInfo.ConvertTime(x.At,zone).DateTime;
                        var member=x.Input.Member??Guid.Empty;
                        var term=hasMemberships && member!=Guid.Empty
                            ?termEvents.Where(e=>e.Member==member && e.At<=x.At && e.Term is not null)
                                .OrderBy(e=>e.At).ThenBy(e=>e.Version).LastOrDefault()?.Term
                            :null;
                        var active=term is not null && term.Plan.Branch==branch && term.Status(DateOnly.FromDateTime(local))=="Active";
                        return new ReportSlotVisit(x.Input.Operation,member,x.At,local,
                            x.Status is not ("Denied" or "Reentry") && !correctionIds.Contains(x.Input.Operation),
                            active?term!.Plan.Code:null,active?term!.Plan.Version:null);
                    }).ToArray();
                    var currentMemberships=hasMemberships?latestTerms.Where(x=>x.Term is not null &&
                            x.Term.Status(end)=="Active" && x.Member.HasValue)
                        .GroupBy(x=>x.Member!.Value).Where(g=>g.Count()==1)
                        .Select(g=>new ReportSlotCurrentMembership(g.Key,g.Single().Term!.Plan.Code,g.Single().Term!.Plan.Version))
                        .ToArray():[];
                    var membershipsUnambiguous=!hasMemberships || !latestTerms.Where(x=>x.Term is not null &&
                            x.Term.Status(end)=="Active" && x.Member.HasValue).GroupBy(x=>x.Member!.Value).Any(g=>g.Count()>1);
                    var slots=ReportSlotAnalyticsBuilder.Build(endUtc.AddTicks(-1),end,slotVisits,snapshots,
                        complete && membershipsUnambiguous,currentMemberships);
                    slotAnalytics=slots;
                }

                var ledgerRows=hasFinance?await w.Db.Database.SqlQuery<FeeRow>($"""
                    SELECT revision AS "Revision",data::text AS "Data" FROM public.member_finance
                    WHERE tenant={w.Scope} AND branch={branch} AND currency={currency}
                      AND business_day>={sourceStart} AND business_day<={end} ORDER BY revision
                    """).ToArrayAsync(ct):[];
                const int agingHistoryLimit=2000;
                var agingRows=hasFinance?await w.Db.Database.SqlQuery<FeeRow>($"""
                    SELECT revision AS "Revision",data::text AS "Data" FROM public.member_finance
                    WHERE tenant={w.Scope} AND branch={branch} AND currency={currency} AND business_day<={end}
                    ORDER BY revision LIMIT {agingHistoryLimit+1}
                    """).ToArrayAsync(ct):[];
                var receivableAging=hasFinance && agingRows.Length<=agingHistoryLimit
                    ?ReceivableAgingBuilder.Build(end,agingRows.Select(x=>x.Decode()),currency):null;
                var paymentAnalytics=hasFinance && agingRows.Length<=agingHistoryLimit
                    ?PaymentAnalyticsBuilder.Build(end,agingRows.Select(x=>x.Decode()),currency):null;
                var packagePerformanceAvailable=hasFinance && hasMemberships && agingRows.Length<=agingHistoryLimit;
                var historicalPeriods=termEvents.Where(x=>x.Term is not null).Select(x=>x.Term!).GroupBy(x=>x.Id)
                    .Select(x=>x.Last()).ToDictionary(x=>x.Id,x=>$"{x.Plan.Code}@v{x.Plan.Version}");
                var packagePerformance=packagePerformanceAvailable
                    ?PackageInvoicePerformanceBuilder.Build(end,agingRows.Select(x=>x.Decode()),historicalPeriods,currency):[];
                var forecastAvailable=hasFinance && hasMemberships && agingRows.Length<=agingHistoryLimit;
                var forecast=forecastAvailable?BusinessForecastBuilder.Build(end,
                    latestTerms.Where(x=>x.Member.HasValue && x.Term is not null)
                        .Select(x=>(x.Member!.Value,x.Term!)),agingRows.Select(x=>x.Decode()),currency):null;
                var financialEvents=hasFinance?ledgerRows.Select(x=>x.Decode()).ToArray():[];
                var financial=hasFinance?FinancialAnalyticsBuilder.Build(window,financialEvents,currency):null;
                var ledger=hasFinance?financialEvents.Select(x=>
                    {
                        var daily=FinancialAnalyticsBuilder.Build(new(x.Day,x.Day),[x],currency);
                        return new AnalyticsLedger(x.Command.Operation,x.Day,currency,daily.NetCollections,
                            daily.OtherIncome,daily.OperatingExpenses);
                    }).ToArray():[];
                var summary=AnalyticsBuilder.Build(window,members,visits,ledger,currency);
                var comparisonMetrics=new Dictionary<string,decimal>(StringComparer.Ordinal);
                IReadOnlyDictionary<string,decimal>? priorMetrics=null;
                if(previousWindow is { } previousRange)
                {
                    var prior=new Dictionary<string,decimal>(StringComparer.Ordinal);
                    if(hasMembers)
                    {
                        var priorSummary=AnalyticsBuilder.Build(previousRange,members,visits,[],currency);
                        comparisonMetrics["members.newRegistrations"]=summary.NewMembers;
                        prior["members.newRegistrations"]=priorSummary.NewMembers;
                    }
                    if(hasAttendance)
                    {
                        var priorSummary=AnalyticsBuilder.Build(previousRange,[],visits,[],currency);
                        comparisonMetrics["attendance.recordedEligibleEntries"]=summary.ConfirmedEntries;
                        prior["attendance.recordedEligibleEntries"]=priorSummary.ConfirmedEntries;
                        comparisonMetrics["attendance.uniqueMembersWithObservations"]=summary.UniqueVisitors;
                        prior["attendance.uniqueMembersWithObservations"]=priorSummary.UniqueVisitors;
                    }
                    if(hasMemberships && membershipReport is not null)
                    {
                        var priorMembership=MembershipAnalyticsBuilder.Build(previousRange,
                            latestTerms.Select(x=>new AnalyticsMembership(x.Term!.Status(previousRange.To),x.Term.Plan.Code,
                                x.Term.Start,x.Term.End,x.Term.Plan.Version,x.Member)),
                            termEvents.Where(x=>x.Action is "assign" or "renew").Select(x=>new AnalyticsMembershipChange(
                                DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(x.At,zone).DateTime),x.Action,x.Member,x.Term?.Start)));
                        comparisonMetrics["memberships.active"]=membershipReport.Active;
                        prior["memberships.active"]=priorMembership.Active;
                        comparisonMetrics["memberships.newAssignments"]=membershipReport.Assignments;
                        prior["memberships.newAssignments"]=priorMembership.Assignments;
                        comparisonMetrics["memberships.renewals"]=membershipReport.Renewals;
                        prior["memberships.renewals"]=priorMembership.Renewals;
                    }
                    if(hasFinance)
                    {
                        var priorFinance=FinancialAnalyticsBuilder.Build(previousRange,financialEvents,currency);
                        comparisonMetrics["finance.netCollections"]=financial!.NetCollections;
                        prior["finance.netCollections"]=priorFinance.NetCollections;
                        comparisonMetrics["finance.cashReceived"]=financial.CashReceived;
                        prior["finance.cashReceived"]=priorFinance.CashReceived;
                        comparisonMetrics["finance.invoicedCharges"]=financial.InvoicedCharges;
                        prior["finance.invoicedCharges"]=priorFinance.InvoicedCharges;
                        comparisonMetrics["finance.otherIncome"]=financial.OtherIncome;
                        prior["finance.otherIncome"]=priorFinance.OtherIncome;
                        comparisonMetrics["finance.operatingExpenses"]=financial.OperatingExpenses;
                        prior["finance.operatingExpenses"]=priorFinance.OperatingExpenses;
                        comparisonMetrics["finance.managementOperatingResult"]=financial.ManagementOperatingResult;
                        prior["finance.managementOperatingResult"]=priorFinance.ManagementOperatingResult;
                    }
                    if(packagePerformanceAvailable)
                    {
                        var priorPackage=PackageInvoicePerformanceBuilder.Build(previousRange.To,agingRows.Select(x=>x.Decode()),
                            historicalPeriods,currency);
                        foreach(var package in packagePerformance)
                        {
                            comparisonMetrics[$"packages.{package.PackageVersion}.outstanding"]=package.Outstanding;
                            prior[$"packages.{package.PackageVersion}.outstanding"]=priorPackage
                                .FirstOrDefault(x=>x.PackageVersion==package.PackageVersion)?.Outstanding??0m;
                        }
                        foreach(var package in priorPackage.Where(x=>packagePerformance.All(y=>y.PackageVersion!=x.PackageVersion)))
                        {
                            comparisonMetrics[$"packages.{package.PackageVersion}.outstanding"]=0m;
                            prior[$"packages.{package.PackageVersion}.outstanding"]=package.Outstanding;
                        }
                    }
                    priorMetrics=prior;
                }
                var periodComparison=ReportComparisonBuilder.Build(window,comparison,previousWindow is null?null:comparisonMetrics,
                    previousWindow is null?null:priorMetrics,comparisonReason);
                var response=new
                {
                    from=start,to=end,currency,
                    comparison=periodComparison,
                    members=hasMembers?new {summary.Registered,summary.Active,summary.NewMembers}:null,
                    memberships=membershipReport,
                    attendance=hasAttendance?new {summary.ConfirmedEntries,summary.UniqueVisitors,
                        peakHour=attendanceTime!.PeakHour,byHour=attendanceTime.ByHour,byWeekday=attendanceTime.ByWeekday,
                        byWeekdayHour=attendanceTime.ByWeekdayHour}:null,
                    timeSlots=slotAnalytics,
                    finance=hasFinance?new {cashReceived=financial!.CashReceived,refunds=financial.Refunds,
                        collections=financial.NetCollections,invoicedCharges=financial.InvoicedCharges,
                        otherIncome=financial.OtherIncome,expenses=financial.OperatingExpenses,
                        managementOperatingResult=financial.ManagementOperatingResult,
                        cashInflow=financial.CashInflow,cashOutflow=financial.CashOutflow,
                        netCashMovement=financial.NetCashMovement,accountMovements=financial.AccountMovements,
                        paymentMethods=financial.PaymentMethods,
                        paymentsAvailable=paymentAnalytics is not null,payments=paymentAnalytics,
                        packagePerformanceAvailable,packagePerformance,
                        forecastAvailable,forecast,
                        receivables=new {available=receivableAging is not null,
                            current=receivableAging?.Current,days1To30=receivableAging?.Days1To30,
                            days31To60=receivableAging?.Days31To60,days61To90=receivableAging?.Days61To90,
                            over90=receivableAging?.Over90,missingDueDate=receivableAging?.MissingDueDate}}:null,
                    daily=summary.Daily.Select(x=>new {x.Day,
                        newMembers=hasMembers?(int?)x.NewMembers:null,
                        confirmedEntries=hasAttendance?(int?)x.ConfirmedEntries:null,
                        uniqueMembers=hasAttendance?(int?)x.UniqueMembers:null,
                        collections=hasFinance?x.Collections:(decimal?)null,
                        income=hasFinance?x.Income:(decimal?)null,
                        expenses=hasFinance?x.Expenses:(decimal?)null})
                };
                if(export!=true) return Results.Ok(response);
                static string N(int? n)=>n?.ToString(CultureInfo.InvariantCulture)??"";
                static string M(decimal? n)=>n?.ToString("0.00",CultureInfo.InvariantCulture)??"";
                w.Record("reports.export");
                var branchName=await w.Db.Database.SqlQuery<string>($"""
                    SELECT "Name" AS "Value" FROM public."Branches" WHERE "TenantId"={w.Scope} AND "Id"={branch}
                    """).SingleOrDefaultAsync(ct) ?? throw new AccessDenied();
                if(format=="pdf")
                {
                    var gymName=await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_Name" AS "Value" FROM public."Tenants" """).SingleAsync(ct);
                    using var reportJson=JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(response, MemberApi.Json));
                    var filters=new[] { $"Branch {branch:D}", $"From {start:yyyy-MM-dd}", $"To {end:yyyy-MM-dd}", $"Currency {currency}" };
                    var pdf=ReportPdfExporter.Create(gymName,branchName,branch,window,currency,
                        TimeZoneInfo.ConvertTime(clock.GetUtcNow(),TimeZoneInfo.Utc),reportJson.RootElement,filters,ct);
                    return Results.File(pdf,"application/pdf","business-report.pdf");
                }
                if(format=="xlsx")
                {
                    var gymName=await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_Name" AS "Value" FROM public."Tenants" """).SingleAsync(ct);
                    var bytes=ReportXlsxExporter.Create(gymName,branch,window,currency,summary,financial,membershipReport,attendanceTime,
                        TimeZoneInfo.ConvertTime(clock.GetUtcNow(),TimeZoneInfo.Utc),slotAnalytics,paymentAnalytics,
                        !hasFinance || paymentAnalytics is not null,packagePerformance,packagePerformanceAvailable,
                        forecast,forecastAvailable,branchName,periodComparison);
                    return Results.File(bytes,"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","business-report.xlsx");
                }
                var csv=new StringBuilder("Date,New members,Recorded eligible entries,Unique members");
                if(hasFinance) csv.Append(",Net collections,Other income,Operating expenses");
                csv.Append("\r\n");
                foreach(var day in summary.Daily)
                {
                    csv.Append(day.Day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)).Append(',')
                        .Append(N(hasMembers?day.NewMembers:null)).Append(',')
                        .Append(N(hasAttendance?day.ConfirmedEntries:null)).Append(',')
                        .Append(N(hasAttendance?day.UniqueMembers:null));
                    if(hasFinance) csv.Append(',').Append(M(day.Collections)).Append(',').Append(M(day.Income)).Append(',').Append(M(day.Expenses));
                    csv.Append("\r\n");
                }
                if(periodComparison.Available)
                {
                    csv.Append("\r\nComparison metric,Current,Previous,Absolute change,Percentage change,Daily average percentage change\r\n");
                    foreach(var (name,metric) in periodComparison.Metrics.OrderBy(x=>x.Key,StringComparer.Ordinal))
                        csv.Append('"').Append(name.Replace("\"","\"\"",StringComparison.Ordinal)).Append('"').Append(',')
                            .Append(M(metric.Current)).Append(',').Append(M(metric.Previous)).Append(',')
                            .Append(M(metric.AbsoluteChange)).Append(',')
                            .Append(metric.PercentageChange is { } percent?percent.ToString("0.00",CultureInfo.InvariantCulture)+"%":"").Append(',')
                            .Append(metric.DailyAveragePercentageChange is { } dailyPercent?dailyPercent.ToString("0.00",CultureInfo.InvariantCulture)+"%":"")
                            .Append("\r\n");
                }
                return Results.File(Encoding.UTF8.GetBytes(csv.ToString()),"text/csv; charset=utf-8","business-report.csv");
            },ct,"reports"));

        app.MapGet("/api/v1/gym/reports/branches",(Guid[] branches,DateOnly? from,DateOnly? to,string currency,
            IdentityStore store,RequestIdentity user,TimeProvider clock,CancellationToken ct)=>
            Run(store,user,clock,false,async(w,p,allowed)=>
            {
                var selected=branches.Distinct().Order().ToArray();
                if(selected.Length is <2 or >32 || selected.Any(x=>!allowed.Contains(x)) ||
                    !p.Permissions.Contains("reports.view")) throw new AccessDenied();
                if(currency is not {Length:3} || !currency.All(char.IsAsciiLetterUpper)) throw new InvalidInput();
                var zoneId=await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_TimeZoneId" AS "Value" FROM public."Tenants" """).SingleAsync(ct);
                var zone=TimeZoneInfo.FindSystemTimeZoneById(zoneId);
                var today=DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(),zone).DateTime);
                var start=from??today.AddDays(-29); var end=to??today;
                if(start>end || end.DayNumber-start.DayNumber>=366) throw new InvalidInput();
                var window=new AnalyticsRange(start,end);
                BranchMemberAggregate[] memberRows=[];
                if(p.Permissions.Contains("members.view"))
                    memberRows=await w.Db.Database.SqlQuery<BranchMemberAggregate>($"""
                        SELECT branch AS "Branch",count(*)::int AS "Registered",
                            count(*) FILTER(WHERE status={(int)MemberStatus.Active})::int AS "Active",
                            count(*) FILTER(WHERE registered>={start} AND registered<={end})::int AS "NewMembers"
                        FROM public.members WHERE tenant={w.Scope} AND branch=ANY({selected}) GROUP BY branch
                        """).ToArrayAsync(ct);
                const int sourceLimit=100_000;
                var visitsByBranch=new Dictionary<Guid,(int Entries,int Unique)>();
                var attendanceAvailable=p.Permissions.Contains("attendance.view");
                if(attendanceAvailable)
                {
                    var rows=await Activities(w).Where(x=>selected.Contains(x.Branch) && x.Kind=="in" &&
                        x.Day>=start && x.Day<=end).OrderBy(x=>x.Revision).Take(sourceLimit+1).ToArrayAsync(ct);
                    attendanceAvailable=rows.Length<=sourceLimit;
                    var decoded=attendanceAvailable?rows.Select(x=>x.Decode()).ToArray():[];
                    var ids=decoded.Select(x=>x.Input.Operation).Distinct().ToArray();
                    var corrected=ids.Length==0?[]:await w.Db.Database.SqlQuery<Guid>($"""
                        SELECT target AS "Value" FROM public.device_activity WHERE tenant={w.Scope}
                            AND branch=ANY({selected}) AND kind='correct' AND target=ANY({ids})
                        """).ToArrayAsync(ct);
                    var corrections=corrected.ToHashSet();
                    foreach(var group in decoded.Where(x=>x.Status is not ("Denied" or "Reentry") &&
                            !corrections.Contains(x.Input.Operation) && x.Input.Member.HasValue)
                            .GroupBy(x=>x.Input.Branch))
                        visitsByBranch[group.Key]=(group.Count(),group.Select(x=>x.Input.Member!.Value).Distinct().Count());
                }
                var financeByBranch=new Dictionary<Guid,FinancialAnalytics>();
                var financeAvailable=p.Permissions.Contains("finance.reports");
                if(financeAvailable)
                {
                    var rows=await w.Db.Database.SqlQuery<FeeRow>($"""
                        SELECT revision AS "Revision",data::text AS "Data" FROM public.member_finance
                        WHERE tenant={w.Scope} AND branch=ANY({selected}) AND currency={currency}
                          AND business_day>={start} AND business_day<={end} ORDER BY revision LIMIT {sourceLimit+1}
                        """).ToArrayAsync(ct);
                    financeAvailable=rows.Length<=sourceLimit;
                    var events=financeAvailable?rows.Select(x=>x.Decode()).ToArray():[];
                    foreach(var group in events.GroupBy(x=>x.Command.Branch))
                        financeByBranch[group.Key]=FinancialAnalyticsBuilder.Build(window,group,currency);
                }
                var rowsOut=selected.Select(branch=>{
                    var m=memberRows.SingleOrDefault(x=>x.Branch==branch);
                    var v=visitsByBranch.GetValueOrDefault(branch);
                    var f=financeByBranch.GetValueOrDefault(branch);
                    return new BranchReportRow(branch,
                        p.Permissions.Contains("members.view")?m?.Registered:null,
                        p.Permissions.Contains("members.view")?m?.Active:null,
                        p.Permissions.Contains("members.view")?m?.NewMembers:null,
                        attendanceAvailable?v.Entries:null,
                        attendanceAvailable?v.Unique:null,
                        financeAvailable?f?.NetCollections:null,
                        financeAvailable?f?.InvoicedCharges:null,
                        financeAvailable?f?.OtherIncome:null,
                        financeAvailable?f?.OperatingExpenses:null,
                        financeAvailable?f?.ManagementOperatingResult:null);
                }).ToArray();
                w.Record("reports.branch_comparison");
                return Results.Ok(new {from=start,to=end,currency,rows=rowsOut,
                    attendanceAvailable,financeAvailable,sourceLimit,
                    attribution="Member account counts use stored home branch; attendance uses visit branch. Financial values use journal branch. Unique visiting members are distinct within each branch and may appear in multiple branches."});
            },ct,"reports"));
    }
}
