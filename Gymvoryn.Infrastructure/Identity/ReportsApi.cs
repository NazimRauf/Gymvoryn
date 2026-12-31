using Gymvoryn.Application.Reporting;
using Gymvoryn.Domain.Members;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using System.Globalization;
using System.Text;

namespace Gymvoryn.Infrastructure.Identity;

internal static partial class MemberApi
{
    private sealed record ReportMember(Guid Id,DateOnly Registered,bool Active);
    private static void MapReports(WebApplication app)
    {
        app.MapGet("/api/v1/gym/reports", (Guid branch,DateOnly? from,DateOnly? to,string currency,bool? export,string? format,
            IdentityStore store,RequestIdentity user,TimeProvider clock,CancellationToken ct)=>
            Run<IResult>(store,user,clock,false,async(w,p,allowed)=>
            {
                if(!allowed.Contains(branch) || !p.Permissions.Contains("reports.view") ||
                    export==true && !p.Permissions.Contains("reports.export")) throw new AccessDenied();
                if(currency is not {Length:3} || !currency.All(char.IsAsciiLetterUpper)) throw new InvalidInput();
                if(format is not null && format is not ("csv" or "xlsx")) throw new InvalidInput();
                var zoneId=await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_TimeZoneId" AS "Value" FROM public."Tenants" """).SingleAsync(ct);
                var zone=TimeZoneInfo.FindSystemTimeZoneById(zoneId);
                var today=DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(),zone).DateTime);
                var start=from??today.AddDays(-29);
                var end=to??today;
                if(start>end || end.DayNumber-start.DayNumber>=366) throw new InvalidInput();
                var window=new AnalyticsRange(start,end);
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

                var activityRows=hasAttendance?await Activities(w).Where(x=>x.Branch==branch && x.Kind=="in" && x.Day>=start && x.Day<=end)
                    .ToArrayAsync(ct):[];
                var operationIds=activityRows.Select(x=>x.Operation).ToArray();
                var corrected=operationIds.Length==0?[]:await w.Db.Database.SqlQuery<Guid>($"""
                    SELECT target AS "Value" FROM public.device_activity
                    WHERE tenant={w.Scope} AND branch={branch} AND kind='correct' AND target=ANY({operationIds})
                    """).ToArrayAsync(ct);
                var correctionIds=corrected.ToHashSet();
                var visits=activityRows.Select(x=>x.Decode()).Select(x=>new AnalyticsVisit(x.Input.Operation,
                    x.Input.Member??Guid.Empty,x.Day,x.Status is not ("Denied" or "Reentry") && !correctionIds.Contains(x.Input.Operation),
                    TimeZoneInfo.ConvertTime(x.At,zone).Hour)).ToArray();
                var attendanceTime=hasAttendance?AttendanceTimeAnalyticsBuilder.Build(window,visits):null;

                var ledgerRows=hasFinance?await w.Db.Database.SqlQuery<FeeRow>($"""
                    SELECT revision AS "Revision",data::text AS "Data" FROM public.member_finance
                    WHERE tenant={w.Scope} AND branch={branch} AND currency={currency}
                      AND business_day>={start} AND business_day<={end} ORDER BY revision
                    """).ToArrayAsync(ct):[];
                const int agingHistoryLimit=2000;
                var agingRows=hasFinance?await w.Db.Database.SqlQuery<FeeRow>($"""
                    SELECT revision AS "Revision",data::text AS "Data" FROM public.member_finance
                    WHERE tenant={w.Scope} AND branch={branch} AND currency={currency} AND business_day<={end}
                    ORDER BY revision LIMIT {agingHistoryLimit+1}
                    """).ToArrayAsync(ct):[];
                var receivableAging=hasFinance && agingRows.Length<=agingHistoryLimit
                    ?ReceivableAgingBuilder.Build(end,agingRows.Select(x=>x.Decode()),currency):null;
                var financialEvents=hasFinance?ledgerRows.Select(x=>x.Decode()).ToArray():[];
                var financial=hasFinance?FinancialAnalyticsBuilder.Build(window,financialEvents,currency):null;
                var ledger=hasFinance?financialEvents.Select(x=>
                    {
                        var daily=FinancialAnalyticsBuilder.Build(new(x.Day,x.Day),[x],currency);
                        return new AnalyticsLedger(x.Command.Operation,x.Day,currency,daily.NetCollections,
                            daily.OtherIncome,daily.OperatingExpenses);
                    }).ToArray():[];
                var summary=AnalyticsBuilder.Build(window,members,visits,ledger,currency);
                var response=new
                {
                    from=start,to=end,currency,
                    members=hasMembers?new {summary.Registered,summary.Active,summary.NewMembers}:null,
                    memberships=membershipReport,
                    attendance=hasAttendance?new {summary.ConfirmedEntries,summary.UniqueVisitors,
                        peakHour=attendanceTime!.PeakHour,byHour=attendanceTime.ByHour,byWeekday=attendanceTime.ByWeekday}:null,
                    finance=hasFinance?new {cashReceived=financial!.CashReceived,refunds=financial.Refunds,
                        collections=financial.NetCollections,invoicedCharges=financial.InvoicedCharges,
                        otherIncome=financial.OtherIncome,expenses=financial.OperatingExpenses,
                        managementOperatingResult=financial.ManagementOperatingResult,
                        cashInflow=financial.CashInflow,cashOutflow=financial.CashOutflow,
                        netCashMovement=financial.NetCashMovement,accountMovements=financial.AccountMovements,
                        paymentMethods=financial.PaymentMethods,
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
                if(format=="xlsx")
                {
                    var gymName=await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_Name" AS "Value" FROM public."Tenants" """).SingleAsync(ct);
                    var bytes=ReportXlsxExporter.Create(gymName,branch,window,currency,summary,financial,membershipReport,attendanceTime,
                        TimeZoneInfo.ConvertTime(clock.GetUtcNow(),TimeZoneInfo.Utc));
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
                return Results.File(Encoding.UTF8.GetBytes(csv.ToString()),"text/csv; charset=utf-8","business-report.csv");
            },ct,"reports"));
    }
}
