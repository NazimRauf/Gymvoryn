using Gymvoryn.Application.Reporting;
using Gymvoryn.Devices.Core;
using Gymvoryn.Domain.Members;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using Gymvoryn.Backup;
using System.Security.Cryptography;

namespace Gymvoryn.Infrastructure.Identity;

internal static partial class MemberApi
{
    private sealed record ReportMember(Guid Id,DateOnly Registered,bool Active);
    private sealed record BranchMemberAggregate(Guid Branch,int Registered,int Active,int NewMembers,int PreviousNewMembers);
    private sealed record ReportSlotPolicyRow(Guid Controller,DateTimeOffset Recorded,string Data,long Revision);
    private sealed record BranchReportRow(Guid Branch,string BranchName,string TimeZoneId,DateOnly From,DateOnly To,
        int? Registered,int? Active,int? NewMembers,
        int? RecordedEligibleEntries,int? UniqueVisitMembers,decimal? Collections,decimal? InvoicedCharges,
        decimal? OtherIncome,decimal? OperatingExpenses,decimal? ManagementOperatingResult,
        ReportPeriodComparison? Comparison);
    private sealed record BranchNameRow(Guid Id,string Name,string? TimeZoneId);
    private sealed record VisitLimitPolicyRow(Guid Member,string Body);
    private static void MapReports(WebApplication app)
    {
        MapSavedReportPreferences(app);
        MapScheduledReportRuns(app);
        app.MapGet("/api/v1/gym/reports", (Guid branch,DateOnly? from,DateOnly? to,string currency,bool? export,string? format,string? comparison,
                    IdentityStore store,RequestIdentity user,TimeProvider clock,BackupRegistry backupRegistry,CancellationToken ct)=>
            Run<IResult>(store,user,clock,false,async(w,p,allowed)=>
            {
                if(!allowed.Contains(branch) || !p.Permissions.Contains("reports.view") ||
                    export==true && !p.Permissions.Contains("reports.export")) throw new AccessDenied();
                if(currency is not {Length:3} || !currency.All(char.IsAsciiLetterUpper)) throw new InvalidInput();
                if(format is not null && format is not ("csv" or "xlsx" or "pdf")) throw new InvalidInput();
                comparison ??= "none";
                if(comparison is not ("none" or "previous-equivalent" or "previous-month" or "previous-year"))
                    throw new InvalidInput();
                var zoneId=await w.Db.Database.SqlQuery<string>($"""
                    SELECT coalesce(nullif(time_zone_id,''),t."Details_TimeZoneId") AS "Value"
                    FROM public."Tenants" t JOIN public."Branches" b ON b."TenantId"=t."Id"
                    WHERE t."Id"={w.Scope} AND b."Id"={branch}
                    """).SingleAsync(ct);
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

                object? visitLimitUtilization=null;
                if(hasAttendance&&p.Permissions.Contains("devices.view"))
                {
                    const int policyLimit=5_000,historyLimit=100_000;
                    var policies=await w.Db.Database.SqlQuery<VisitLimitPolicyRow>($"""
                        SELECT DISTINCT ON (member) member AS "Member",body::text AS "Body"
                        FROM public.access_settings WHERE tenant={w.Scope} AND branch={branch} AND kind='visits'
                        ORDER BY member,version DESC,recorded DESC LIMIT {policyLimit+1}
                        """).ToArrayAsync(ct);
                    var recent=await Activities(w).Where(x=>x.Branch==branch&&x.Kind=="in"&&x.Day>=start.AddDays(-31)&&x.Day<=end)
                        .OrderBy(x=>x.Revision).Take(historyLimit+1).ToArrayAsync(ct);
                    if(policies.Length>policyLimit||recent.Length>historyLimit)
                        visitLimitUtilization=new {available=false,reason=policies.Length>policyLimit?"policy_history_limit":"visit_history_limit"};
                    else
                    {
                        try
                        {
                            var decoded=recent.Select(x=>x.Decode()).Where(x=>x.Input.Member.HasValue&&x.Status is ("Recorded" or "Overridden")).ToArray();
                            var operations=decoded.Select(x=>x.Input.Operation).ToArray();
                            var limitCorrections=operations.Length==0?[]:await w.Db.Database.SqlQuery<Guid>($"""
                                SELECT target AS "Value" FROM public.device_activity WHERE tenant={w.Scope} AND branch={branch}
                                  AND kind='correct' AND target=ANY({operations})
                                """).ToArrayAsync(ct);
                            var settings=policies.Select(x=>new VisitLimitPolicyFact(x.Member,
                                JsonSerializer.Deserialize<VisitLimits>(x.Body,Json)?.Daily,
                                JsonSerializer.Deserialize<VisitLimits>(x.Body,Json)?.Weekly,
                                JsonSerializer.Deserialize<VisitLimits>(x.Body,Json)?.Monthly)).ToArray();
                            var counted=decoded.Where(x=>!limitCorrections.Contains(x.Input.Operation))
                                .Select(x=>new VisitLimitVisitFact(x.Input.Operation,x.Input.Member!.Value,x.Day)).ToArray();
                            visitLimitUtilization=VisitLimitUtilizationBuilder.Build(window,settings,counted,recent.Length<=historyLimit);
                        }
                        catch(JsonException)
                        { visitLimitUtilization=new {available=false,reason="stored_policy_invalid"}; }
                    }
                }
                else visitLimitUtilization=new {available=false,reason="permission_unavailable"};

                object? deviceAnalytics=null;
                if(p.Permissions.Contains("devices.view"))
                {
                    const int deviceLimit=10_000;
                    var deviceRows=await Activities(w).Where(x=>x.Branch==branch&&new[]{"register","edit","diagnose"}.Contains(x.Kind))
                        .OrderByDescending(x=>x.Revision).Take(deviceLimit+1).ToArrayAsync(ct);
                    if(deviceRows.Length>deviceLimit) deviceAnalytics=new {available=false,reason="device_event_limit"};
                    else
                    {
                        var facts=deviceRows.Select(x=>x.Decode()).ToArray();
                        var registered=facts.Where(x=>x.Input.Kind=="register"&&x.Input.Configuration is not null)
                            .GroupBy(x=>(x.Input.Configuration!.Vendor,x.Input.Configuration.Model))
                            .Select(g=>new {manufacturer=g.Key.Vendor,model=g.Key.Model,registrationRecords=g.Count()})
                            .OrderBy(x=>x.manufacturer,StringComparer.Ordinal).ThenBy(x=>x.model,StringComparer.Ordinal).ToArray();
                        deviceAnalytics=new {available=true,registeredConfigurationRecords=registered.Sum(x=>x.registrationRecords),byManufacturerAndModel=registered,
                            lastRecordedDeviceEvent=facts.Length==0?(DateTimeOffset?)null:facts.Max(x=>x.At),connectivity="unavailable_from_event_history",
                            physicalQualification="unverified",syntheticClassification="unavailable"};
                    }
                }
                else deviceAnalytics=new {available=false,reason="permission_unavailable"};

                object? backupHealth=null;
                if(p.Permissions.Contains("backup.view"))
                    backupHealth=new[]{branch}.Select(id=>
                    {
                        var binding=backupRegistry.Find(w.Scope,id);
                        if(binding is null) return (object)new {branch=id,available=false,reason="destination_unconfigured"};
                        try
                        {
                            var state=binding.Store().Read();
                            return (object)new {branch=id,available=true,overdue=state.Overdue(clock.GetUtcNow()),
                                lastSuccessful=state.Jobs.LastOrDefault(j=>j.Stage==Stage.Completed&&j.Code!="integrity_failure")?.At,
                                recentFailures=state.Jobs.Count(j=>j.Stage==Stage.Failed||j.Code=="integrity_failure"),
                                restoreQualification="not_established_by_backup_health"};
                        }
                        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or CryptographicException)
                        { return (object)new {branch=id,available=false,reason="storage_or_key_unavailable"}; }
                    }).ToArray();
                else backupHealth=new {available=false,reason="permission_unavailable"};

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
                    visitLimitUtilization=new {provenance="Recorded qualifying attendance observations; not physical occupancy.",result=visitLimitUtilization},
                    accessDecisions=new {available=false,reason="no_persisted_authorization_decision_stream",provenance="Attendance observations are not authorization decisions."},
                    staffActivity=new {available=false,reason="branch_attribution_unavailable"},
                    devices=deviceAnalytics,backupHealth,
                    historicalCoverage=new {status="unknown",reason="No persisted source-history coverage watermark exists; period values reflect available records only."},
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
            bool? export,string? format,string? comparison,string? dateRange,
            IdentityStore store,RequestIdentity user,TimeProvider clock,BackupRegistry backupRegistry,CancellationToken ct)=>
            Run<IResult>(store,user,clock,false,async(w,p,allowed)=>
            {
                var selected=branches.Distinct().Order().ToArray();
                var requestedExport=export==true||format is not null;
                if(selected.Length is <2 or >32 || selected.Any(x=>!allowed.Contains(x)) ||
                    !p.Permissions.Contains("reports.view") || requestedExport && !p.Permissions.Contains("reports.export")) throw new AccessDenied();
                if(currency is not {Length:3} || !currency.All(char.IsAsciiLetterUpper)) throw new InvalidInput();
                if(format is not null && format is not ("csv" or "xlsx" or "pdf")) throw new InvalidInput();
                comparison??="none";
                if(comparison is not ("none" or "previous-equivalent" or "previous-month" or "previous-year")) throw new InvalidInput();
                if(dateRange is not null && !SavedReportRules.Ranges.Contains(dateRange,StringComparer.Ordinal)) throw new InvalidInput();
                if((dateRange=="custom" && (from is null||to is null)) ||
                    (dateRange is not null && dateRange!="custom" && (from is not null||to is not null))) throw new InvalidInput();
                var branchNames=await w.Db.Database.SqlQuery<BranchNameRow>($"""
                    SELECT b."Id" AS "Id",b."Name" AS "Name",b.time_zone_id AS "TimeZoneId"
                    FROM public."Branches" b WHERE b."TenantId"={w.Scope} AND b."Id"=ANY({selected}) AND b."Status"=1
                    """).ToArrayAsync(ct);
                if(branchNames.Length!=selected.Length) throw new AccessDenied();
                var tenantZoneId=await w.Db.Database.SqlQuery<string>($"""
                    SELECT "Details_TimeZoneId" AS "Value" FROM public."Tenants" WHERE "Id"={w.Scope}
                    """).SingleAsync(ct);
                Func<DateOnly,(DateOnly From,DateOnly To)>? resolveSavedRange=dateRange is null or "custom"
                    ? null : today=>SavedReportRules.Resolve(dateRange,today,null,null);
                var branchWindows=BranchReportingWindowBuilder.Build(branchNames.Select(x=>new ReportBranchTimeZone(x.Id,x.TimeZoneId)),
                    tenantZoneId,from,to,clock.GetUtcNow(),comparison,resolveSavedRange).ToDictionary(x=>x.Branch);
                var windowsJson=JsonSerializer.Serialize(branchWindows.Values.Select(x=>new
                {
                    branch=x.Branch,from_day=x.Current.From,to_day=x.Current.To,
                    previous_from=x.Previous?.From,previous_to=x.Previous?.To
                }),Json);
                var sourceStart=branchWindows.Values.Select(x=>x.Previous?.From??x.Current.From).Min();
                var sourceEnd=branchWindows.Values.Max(x=>x.Current.To);
                var reportFrom=branchWindows.Values.Min(x=>x.Current.From);
                var reportTo=branchWindows.Values.Max(x=>x.Current.To);
                BranchMemberAggregate[] memberRows=[];
                if(p.Permissions.Contains("members.view"))
                    memberRows=await w.Db.Database.SqlQuery<BranchMemberAggregate>($"""
                        WITH branch_ranges AS (
                            SELECT branch,from_day,to_day,previous_from,previous_to
                            FROM jsonb_to_recordset({windowsJson}::jsonb)
                                AS x(branch uuid,from_day date,to_day date,previous_from date,previous_to date)
                        )
                        SELECT m.branch AS "Branch",count(*)::int AS "Registered",
                            count(*) FILTER(WHERE m.status={(int)MemberStatus.Active})::int AS "Active",
                            count(*) FILTER(WHERE m.registered BETWEEN branch_ranges.from_day AND branch_ranges.to_day)::int AS "NewMembers",
                            count(*) FILTER(WHERE m.registered BETWEEN branch_ranges.previous_from AND branch_ranges.previous_to)::int AS "PreviousNewMembers"
                        FROM public.members m JOIN branch_ranges ON branch_ranges.branch=m.branch
                        WHERE m.tenant={w.Scope} GROUP BY m.branch
                        """).ToArrayAsync(ct);
                const int sourceLimit=100_000;
                var visitsByBranch=new Dictionary<Guid,(int Entries,int Unique)>();
                var previousVisitsByBranch=new Dictionary<Guid,(int Entries,int Unique)>();
                var attendanceAvailable=p.Permissions.Contains("attendance.view");
                if(attendanceAvailable)
                {
                    var rows=await Activities(w).Where(x=>selected.Contains(x.Branch) && x.Kind=="in" &&
                        x.Day>=sourceStart && x.Day<=sourceEnd).OrderBy(x=>x.Revision).Take(sourceLimit+1).ToArrayAsync(ct);
                    attendanceAvailable=rows.Length<=sourceLimit;
                    var decoded=attendanceAvailable?rows.Select(x=>x.Decode()).ToArray():[];
                    var ids=decoded.Select(x=>x.Input.Operation).Distinct().ToArray();
                    var corrected=ids.Length==0?[]:await w.Db.Database.SqlQuery<Guid>($"""
                        SELECT target AS "Value" FROM public.device_activity WHERE tenant={w.Scope}
                            AND branch=ANY({selected}) AND kind='correct' AND target=ANY({ids})
                        """).ToArrayAsync(ct);
                    var corrections=corrected.ToHashSet();
                    var eligible=decoded.Where(x=>x.Status is not ("Denied" or "Reentry") &&
                        !corrections.Contains(x.Input.Operation) && x.Input.Member.HasValue).ToArray();
                    foreach(var branch in selected)
                    {
                        var branchWindow=branchWindows[branch];
                        var current=eligible.Where(x=>x.Input.Branch==branch&&x.Day>=branchWindow.Current.From&&x.Day<=branchWindow.Current.To).ToArray();
                        visitsByBranch[branch]=(current.Length,current.Select(x=>x.Input.Member!.Value).Distinct().Count());
                        if(branchWindow.Previous is { } prior)
                        {
                            var previous=eligible.Where(x=>x.Input.Branch==branch&&x.Day>=prior.From&&x.Day<=prior.To).ToArray();
                            previousVisitsByBranch[branch]=(previous.Length,previous.Select(x=>x.Input.Member!.Value).Distinct().Count());
                        }
                    }
                }
                var financeByBranch=new Dictionary<Guid,FinancialAnalytics>();
                var previousFinanceByBranch=new Dictionary<Guid,FinancialAnalytics>();
                FinancialEvent[] financeEvents=[];
                var financeAvailable=p.Permissions.Contains("finance.reports");
                if(financeAvailable)
                {
                    var rows=await w.Db.Database.SqlQuery<FeeRow>($"""
                        SELECT revision AS "Revision",data::text AS "Data" FROM public.member_finance
                        WHERE tenant={w.Scope} AND branch=ANY({selected}) AND currency={currency}
                          AND business_day>={sourceStart} AND business_day<={sourceEnd} ORDER BY revision LIMIT {sourceLimit+1}
                        """).ToArrayAsync(ct);
                    financeAvailable=rows.Length<=sourceLimit;
                    financeEvents=financeAvailable?rows.Select(x=>x.Decode()).ToArray():[];
                    foreach(var branch in selected)
                    {
                        var branchWindow=branchWindows[branch];
                        var current=financeEvents.Where(x=>x.Command.Branch==branch&&x.Day>=branchWindow.Current.From&&x.Day<=branchWindow.Current.To);
                        financeByBranch[branch]=FinancialAnalyticsBuilder.Build(branchWindow.Current,current,currency);
                        if(branchWindow.Previous is { } prior)
                        {
                            var previous=financeEvents.Where(x=>x.Command.Branch==branch&&x.Day>=prior.From&&x.Day<=prior.To);
                            previousFinanceByBranch[branch]=FinancialAnalyticsBuilder.Build(prior,previous,currency);
                        }
                    }
                }
                var rowsOut=selected.Select(branch=>{
                    var m=memberRows.SingleOrDefault(x=>x.Branch==branch);
                    var branchWindow=branchWindows[branch];
                    var v=visitsByBranch.GetValueOrDefault(branch);
                    var f=financeByBranch.GetValueOrDefault(branch);
                    var pv=previousVisitsByBranch.GetValueOrDefault(branch);
                    var pf=previousFinanceByBranch.GetValueOrDefault(branch);
                    var currentMetrics=new Dictionary<string,decimal>(StringComparer.Ordinal);
                    var priorMetrics=new Dictionary<string,decimal>(StringComparer.Ordinal);
                    if(p.Permissions.Contains("members.view")) { currentMetrics["members.newRegistrations"]=m?.NewMembers??0; priorMetrics["members.newRegistrations"]=m?.PreviousNewMembers??0; }
                    if(attendanceAvailable) { currentMetrics["attendance.recordedEligibleEntries"]=v.Entries; priorMetrics["attendance.recordedEligibleEntries"]=pv.Entries;
                        currentMetrics["attendance.uniqueMembersWithObservations"]=v.Unique; priorMetrics["attendance.uniqueMembersWithObservations"]=pv.Unique; }
                    if(financeAvailable&&f is not null) { currentMetrics["finance.netCollections"]=f.NetCollections; priorMetrics["finance.netCollections"]=pf?.NetCollections??0;
                        currentMetrics["finance.invoicedCharges"]=f.InvoicedCharges; priorMetrics["finance.invoicedCharges"]=pf?.InvoicedCharges??0;
                        currentMetrics["finance.otherIncome"]=f.OtherIncome; priorMetrics["finance.otherIncome"]=pf?.OtherIncome??0;
                        currentMetrics["finance.operatingExpenses"]=f.OperatingExpenses; priorMetrics["finance.operatingExpenses"]=pf?.OperatingExpenses??0; }
                    var period=ReportComparisonBuilder.Build(branchWindow.Current,comparison,
                        branchWindow.Previous is null?null:currentMetrics,
                        branchWindow.Previous is null?null:priorMetrics,branchWindow.ComparisonReason);
                    return new BranchReportRow(branch,branchNames.Single(x=>x.Id==branch).Name,branchWindow.TimeZoneId,
                        branchWindow.Current.From,branchWindow.Current.To,
                        p.Permissions.Contains("members.view")?m?.Registered:null,
                        p.Permissions.Contains("members.view")?m?.Active:null,
                        p.Permissions.Contains("members.view")?m?.NewMembers:null,
                        attendanceAvailable?v.Entries:null,
                        attendanceAvailable?v.Unique:null,
                        financeAvailable?f?.NetCollections:null,
                        financeAvailable?f?.InvoicedCharges:null,
                        financeAvailable?f?.OtherIncome:null,
                        financeAvailable?f?.OperatingExpenses:null,
                        financeAvailable?f?.ManagementOperatingResult:null,comparison=="none"?null:period);
                }).ToArray();
                w.Record("reports.branch_comparison");
                var report=new {from=reportFrom,to=reportTo,currency,comparison,
                    periodSemantics="Rows use each branch's local timezone for default date bounds. Explicit date bounds are common calendar dates across selected branches.",rows=rowsOut,
                    attendanceAvailable,financeAvailable,sourceLimit,
                    attribution="Member account counts use stored home branch; attendance uses visit branch. Recorded eligible observations are not proof of physical entry or occupancy. Financial values use journal branch. Unique visiting members are distinct within each branch and may appear in multiple branches."};
                if(!requestedExport) return Results.Ok(report);
                var outputFormat=format??"csv";
                var gymName=await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_Name" AS "Value" FROM public."Tenants"""
                    ).SingleAsync(ct);
                if(outputFormat=="csv")
                {
                    static string CsvSafe(string value)
                    {
                        var safe=value.Length>0&&value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'"+value : value;
                        return "\""+safe.Replace("\"","\"\"",StringComparison.Ordinal)+"\"";
                    }
                    var csv=new StringBuilder("Branch,Branch name,Branch timezone,Branch period from,Branch period to,Registered members,Active members,New members,Recorded eligible entries,Unique members with observations,Net collections,Invoiced charges,Other income,Operating expenses,Management operating result,Comparison");
                    csv.Append("\r\n");
                    foreach(var row in rowsOut)
                    {
                        csv.Append(row.Branch.ToString("D")).Append(',').Append(CsvSafe(row.BranchName)).Append(',').Append(CsvSafe(row.TimeZoneId)).Append(',')
                            .Append(row.From.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)).Append(',').Append(row.To.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)).Append(',')
                            .Append(row.Registered?.ToString(CultureInfo.InvariantCulture)??"").Append(',').Append(row.Active?.ToString(CultureInfo.InvariantCulture)??"").Append(',')
                            .Append(row.NewMembers?.ToString(CultureInfo.InvariantCulture)??"").Append(',').Append(row.RecordedEligibleEntries?.ToString(CultureInfo.InvariantCulture)??"").Append(',')
                            .Append(row.UniqueVisitMembers?.ToString(CultureInfo.InvariantCulture)??"").Append(',')
                            .Append(row.Collections?.ToString("0.00",CultureInfo.InvariantCulture)??"").Append(',').Append(row.InvoicedCharges?.ToString("0.00",CultureInfo.InvariantCulture)??"").Append(',')
                            .Append(row.OtherIncome?.ToString("0.00",CultureInfo.InvariantCulture)??"").Append(',').Append(row.OperatingExpenses?.ToString("0.00",CultureInfo.InvariantCulture)??"").Append(',')
                            .Append(row.ManagementOperatingResult?.ToString("0.00",CultureInfo.InvariantCulture)??"")
                            .Append(',').Append(CsvSafe(row.Comparison is null?"":JsonSerializer.Serialize(row.Comparison))).Append("\r\n");
                    }
                    if(csv.Length>8*1024*1024) throw new InvalidInput();
                    return Results.File(Encoding.UTF8.GetBytes(csv.ToString()),"text/csv; charset=utf-8","branch-comparison.csv");
                }
                if(outputFormat=="xlsx")
                {
                    using var workbook=new XLWorkbook(); var meta=workbook.Worksheets.Add("Report details");
                    meta.Cell(1,1).Value="Gymvoryn authorized branch comparison"; meta.Cell(2,1).Value="Gym"; meta.Cell(2,2).Value=gymName;
                    meta.Cell(3,1).Value="Generated (UTC)"; meta.Cell(3,2).Value=clock.GetUtcNow().UtcDateTime;
                    meta.Cell(4,1).Value="Overall period from"; meta.Cell(4,2).Value=reportFrom.ToDateTime(TimeOnly.MinValue);
                    meta.Cell(5,1).Value="Overall period to"; meta.Cell(5,2).Value=reportTo.ToDateTime(TimeOnly.MinValue); meta.Cell(6,1).Value="Currency"; meta.Cell(6,2).Value=currency;
                    meta.Cell(7,1).Value="Comparison"; meta.Cell(7,2).Value=comparison;
                    meta.Cell(8,1).Value="Authorized branches"; meta.Cell(8,2).Value=string.Join(", ",rowsOut.Select(x=>x.BranchName)); meta.Columns().AdjustToContents();
                    var sheet=workbook.Worksheets.Add("Branch comparison");
                    sheet.Cell(1,1).InsertData(new[]{new[]{"Branch id","Branch name","Branch timezone","From","To","Registered","Active","New","Recorded eligible entries","Unique members with observations","Net collections","Invoiced charges","Other income","Operating expenses","Management operating result","Comparison details"}});
                    var index=2; foreach(var row in rowsOut) { sheet.Cell(index,1).Value=row.Branch.ToString("D"); sheet.Cell(index,2).Value=row.BranchName;
                        sheet.Cell(index,3).Value=row.TimeZoneId; sheet.Cell(index,4).Value=row.From.ToDateTime(TimeOnly.MinValue);
                        sheet.Cell(index,5).Value=row.To.ToDateTime(TimeOnly.MinValue);
                        if(row.Registered.HasValue)sheet.Cell(index,6).Value=row.Registered.Value;if(row.Active.HasValue)sheet.Cell(index,7).Value=row.Active.Value;
                        if(row.NewMembers.HasValue)sheet.Cell(index,8).Value=row.NewMembers.Value;if(row.RecordedEligibleEntries.HasValue)sheet.Cell(index,9).Value=row.RecordedEligibleEntries.Value;
                        if(row.UniqueVisitMembers.HasValue)sheet.Cell(index,10).Value=row.UniqueVisitMembers.Value;if(row.Collections.HasValue)sheet.Cell(index,11).Value=row.Collections.Value;
                        if(row.InvoicedCharges.HasValue)sheet.Cell(index,12).Value=row.InvoicedCharges.Value;if(row.OtherIncome.HasValue)sheet.Cell(index,13).Value=row.OtherIncome.Value;
                        if(row.OperatingExpenses.HasValue)sheet.Cell(index,14).Value=row.OperatingExpenses.Value;if(row.ManagementOperatingResult.HasValue)sheet.Cell(index,15).Value=row.ManagementOperatingResult.Value;
                        sheet.Cell(index,16).Value=row.Comparison is null?"":JsonSerializer.Serialize(row.Comparison); index++; }
                    var totals=index; sheet.Cell(totals,2).Value="Branch total";
                    if(financeAvailable)
                    {
                        sheet.Cell(totals,11).Value=rowsOut.Sum(x=>x.Collections??0m);
                        sheet.Cell(totals,12).Value=rowsOut.Sum(x=>x.InvoicedCharges??0m);
                        sheet.Cell(totals,13).Value=rowsOut.Sum(x=>x.OtherIncome??0m);
                        sheet.Cell(totals,14).Value=rowsOut.Sum(x=>x.OperatingExpenses??0m);
                        sheet.Cell(totals,15).Value=rowsOut.Sum(x=>x.ManagementOperatingResult??0m);
                        sheet.Range(2,11,totals,15).Style.NumberFormat.Format="#,##0.00";
                    }
                    sheet.Range(2,4,Math.Max(2,totals-1),5).Style.NumberFormat.Format="yyyy-mm-dd";
                    sheet.Range(1,1,1,16).Style.Font.Bold=true; sheet.Range(totals,2,totals,15).Style.Font.Bold=true;
                    sheet.SheetView.FreezeRows(1); sheet.Columns().AdjustToContents();
                    using var stream=new MemoryStream(); workbook.SaveAs(stream); if(stream.Length>8*1024*1024) throw new InvalidInput();
                    return Results.File(stream.ToArray(),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","branch-comparison.xlsx");
                }
                var pdfJson=JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(report,Json));
                using(pdfJson)
                {
                    var pdf=ReportPdfExporter.Create(gymName,$"{rowsOut.Length} authorized branches",selected[0],
                        new AnalyticsRange(reportFrom,reportTo),currency,
                        TimeZoneInfo.ConvertTime(clock.GetUtcNow(),TimeZoneInfo.Utc),pdfJson.RootElement,
                        [$"Branches: {selected.Length}",$"Comparison: {comparison}","Member counts use home branch; attendance uses visit branch; observations are not occupancy."],ct);
                    if(pdf.Length>8*1024*1024) throw new InvalidInput();
                    return Results.File(pdf,"application/pdf","branch-comparison.pdf");
                }
            },ct,"reports"));
    }
}
