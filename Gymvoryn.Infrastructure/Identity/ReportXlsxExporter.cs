using ClosedXML.Excel;
using Gymvoryn.Application.Reporting;

namespace Gymvoryn.Infrastructure.Identity;

internal static class ReportXlsxExporter
{
    public static byte[] Create(string gymName,Guid branch,AnalyticsRange range,string currency,
        BusinessAnalytics summary,FinancialAnalytics? finance,MembershipAnalytics? memberships,
        AttendanceTimeAnalytics? attendance,DateTimeOffset generatedAt,ReportSlotAnalytics? timeSlots=null,
        PaymentAnalytics? payments=null,bool paymentAnalyticsAvailable=true,
        IReadOnlyList<PackageInvoicePerformance>? packagePerformance=null,bool packagePerformanceAvailable=true,
        BusinessForecast? forecast=null,bool forecastAvailable=true,string? branchName=null,
        ReportPeriodComparison? comparison=null)
    {
        using var workbook=new XLWorkbook();
        var overview=workbook.Worksheets.Add("Summary");
        overview.Cell(1,1).Value="Gymvoryn business report";
        overview.Cell(2,1).Value="Gym"; overview.Cell(2,2).Value=gymName;
        overview.Cell(3,1).Value="Authorized branch"; overview.Cell(3,2).Value=branchName??branch.ToString("D");
        overview.Cell(4,1).Value="From"; overview.Cell(4,2).Value=range.From.ToDateTime(TimeOnly.MinValue);
        overview.Cell(5,1).Value="To"; overview.Cell(5,2).Value=range.To.ToDateTime(TimeOnly.MinValue);
        overview.Cell(6,1).Value="Generated (UTC)"; overview.Cell(6,2).Value=generatedAt.UtcDateTime;
        overview.Cell(7,1).Value="Currency"; overview.Cell(7,2).Value=currency;
        var metricRow=9;
        void Metric(string name,decimal value)
        {
            overview.Cell(metricRow,1).Value=name;
            overview.Cell(metricRow,2).Value=value;
            overview.Cell(metricRow,2).Style.NumberFormat.Format="#,##0.00;[Red]-#,##0.00";
            metricRow++;
        }
        if(finance is { } f)
        {
            Metric("Cash received",f.CashReceived); Metric("Refunds and reversals",f.Refunds);
            Metric("Net collections",f.NetCollections); Metric("Invoiced charges",f.InvoicedCharges);
            Metric("Other income",f.OtherIncome); Metric("Operating expenses",f.OperatingExpenses);
            Metric("Management operating result (not statutory accounting)",f.ManagementOperatingResult);
            Metric("External net cash movement",f.NetCashMovement);
        }
        if(memberships is { } m)
        {
            overview.Cell(metricRow,1).Value="Active memberships"; overview.Cell(metricRow++,2).Value=m.Active;
            overview.Cell(metricRow,1).Value="Membership renewals in period"; overview.Cell(metricRow++,2).Value=m.Renewals;
            overview.Cell(metricRow,1).Value="30-day cohort not renewed (not confirmed churn)"; overview.Cell(metricRow++,2).Value=m.NotRenewedWithin30Days;
        }
        if(attendance is { } a)
        {
            overview.Cell(metricRow,1).Value="Recorded eligible entry observations"; overview.Cell(metricRow++,2).Value=a.RecordedEntries;
            overview.Cell(metricRow,1).Value="Unique members with observations"; overview.Cell(metricRow++,2).Value=a.UniqueMembers;
        }
        overview.Range(1,1,1,2).Merge().Style.Font.Bold=true;
        overview.SheetView.FreezeRows(1);

        if(comparison is { Available:true })
        {
            var sheet=workbook.Worksheets.Add("Period comparison");
            sheet.Cell(1,1).Value="Metric"; sheet.Cell(1,2).Value="Current";
            sheet.Cell(1,3).Value="Previous"; sheet.Cell(1,4).Value="Absolute change";
            sheet.Cell(1,5).Value="Percentage change"; sheet.Cell(1,6).Value="Daily average percentage change";
            sheet.Range(1,1,1,6).Style.Font.Bold=true;
            sheet.Cell(2,1).Value="Current period"; sheet.Cell(2,2).Value=$"{comparison.CurrentFrom:yyyy-MM-dd} to {comparison.CurrentTo:yyyy-MM-dd}";
            sheet.Cell(3,1).Value="Previous period"; sheet.Cell(3,2).Value=$"{comparison.PreviousFrom:yyyy-MM-dd} to {comparison.PreviousTo:yyyy-MM-dd}";
            var row=5;
            foreach(var (name,value) in comparison.Metrics.OrderBy(x=>x.Key,StringComparer.Ordinal))
            {
                sheet.Cell(row,1).Value=name; sheet.Cell(row,2).Value=value.Current;
                sheet.Cell(row,3).Value=value.Previous; sheet.Cell(row,4).Value=value.AbsoluteChange;
                if(value.PercentageChange is { } percent) sheet.Cell(row,5).Value=percent/100m;
                for(var column=2;column<=4;column++) sheet.Cell(row,column).Style.NumberFormat.Format="#,##0.00;[Red]-#,##0.00";
                sheet.Cell(row,5).Style.NumberFormat.Format="0.00%;[Red]-0.00%";
                if(value.DailyAveragePercentageChange is { } dailyPercent) sheet.Cell(row,6).Value=dailyPercent/100m;
                sheet.Cell(row,6).Style.NumberFormat.Format="0.00%;[Red]-0.00%";
                row++;
            }
            sheet.SheetView.FreezeRows(4); sheet.RangeUsed()?.SetAutoFilter();
        }

        var daily=workbook.Worksheets.Add("Daily activity");
        var headers=new[]{"Date","New members","Recorded eligible entries","Unique members","Net collections","Other income","Operating expenses"};
        for(var i=0;i<headers.Length;i++) { daily.Cell(1,i+1).Value=headers[i]; daily.Cell(1,i+1).Style.Font.Bold=true; }
        for(var i=0;i<summary.Daily.Length;i++)
        {
            var item=summary.Daily[i]; var row=i+2;
            daily.Cell(row,1).Value=item.Day.ToDateTime(TimeOnly.MinValue);
            daily.Cell(row,1).Style.DateFormat.Format="yyyy-mm-dd";
            daily.Cell(row,2).Value=item.NewMembers; daily.Cell(row,3).Value=item.ConfirmedEntries;
            daily.Cell(row,4).Value=item.UniqueMembers; daily.Cell(row,5).Value=item.Collections;
            daily.Cell(row,6).Value=item.Income; daily.Cell(row,7).Value=item.Expenses;
            for(var column=5;column<=7;column++) daily.Cell(row,column).Style.NumberFormat.Format="#,##0.00;[Red]-#,##0.00";
        }
        daily.SheetView.FreezeRows(1);
        daily.RangeUsed()?.SetAutoFilter();

        if(finance is { AccountMovements.Count: >0 } accounts)
        {
            var sheet=workbook.Worksheets.Add("Account movement");
            var labels=new[]{"Account","External debits","External credits","Opening balance movement","Internal transfer net"};
            for(var i=0;i<labels.Length;i++) { sheet.Cell(1,i+1).Value=labels[i]; sheet.Cell(1,i+1).Style.Font.Bold=true; }
            for(var i=0;i<accounts.AccountMovements.Count;i++)
            {
                var item=accounts.AccountMovements[i]; var row=i+2;
                sheet.Cell(row,1).Value=item.Account;
                sheet.Cell(row,2).Value=item.ExternalDebit; sheet.Cell(row,3).Value=item.ExternalCredit;
                sheet.Cell(row,4).Value=item.OpeningBalanceNet; sheet.Cell(row,5).Value=item.InternalTransferNet;
                for(var column=2;column<=5;column++) sheet.Cell(row,column).Style.NumberFormat.Format="#,##0.00;[Red]-#,##0.00";
            }
            sheet.SheetView.FreezeRows(1); sheet.RangeUsed()?.SetAutoFilter();
        }

        if(finance is { PaymentMethods.Count: >0 } methods)
        {
            var sheet=workbook.Worksheets.Add("Payment methods");
            var labels=new[]{"Recorded method","Collections","Refunds and reversals","Net collections"};
            for(var i=0;i<labels.Length;i++) { sheet.Cell(1,i+1).Value=labels[i]; sheet.Cell(1,i+1).Style.Font.Bold=true; }
            for(var i=0;i<methods.PaymentMethods.Count;i++)
            {
                var item=methods.PaymentMethods[i]; var row=i+2;
                sheet.Cell(row,1).Value=item.Method;
                sheet.Cell(row,2).Value=item.Collections; sheet.Cell(row,3).Value=item.Refunds;
                sheet.Cell(row,4).Value=item.NetCollections;
                for(var column=2;column<=4;column++) sheet.Cell(row,column).Style.NumberFormat.Format="#,##0.00;[Red]-#,##0.00";
            }
            sheet.SheetView.FreezeRows(1); sheet.RangeUsed()?.SetAutoFilter();
        }

        if(payments is { } p)
        {
            var sheet=workbook.Worksheets.Add("Invoices and payments");
            sheet.Cell(1,1).Value="Invoice status"; sheet.Cell(1,2).Value="Count"; sheet.Cell(1,3).Value="Invoiced";
            sheet.Cell(1,4).Value="Paid"; sheet.Cell(1,5).Value="Credited"; sheet.Cell(1,6).Value="Outstanding";
            sheet.Range(1,1,1,6).Style.Font.Bold=true;
            var rows=new[]{("Paid",p.Paid),("Partially paid",p.PartiallyPaid),("Unpaid",p.Unpaid),
                ("Overdue",p.Overdue),("Credited",p.Credited)};
            for(var i=0;i<rows.Length;i++)
            {
                var row=i+2; var item=rows[i]; sheet.Cell(row,1).Value=item.Item1;
                sheet.Cell(row,2).Value=item.Item2.InvoiceCount; sheet.Cell(row,3).Value=item.Item2.Invoiced;
                sheet.Cell(row,4).Value=item.Item2.Paid; sheet.Cell(row,5).Value=item.Item2.Credited;
                sheet.Cell(row,6).Value=item.Item2.Outstanding;
                for(var column=3;column<=6;column++) sheet.Cell(row,column).Style.NumberFormat.Format="#,##0.00;[Red]-#,##0.00";
            }
            sheet.Cell(8,1).Value="Payment measure"; sheet.Cell(8,2).Value="Count"; sheet.Cell(8,3).Value="Amount";
            sheet.Range(8,1,8,3).Style.Font.Bold=true;
            var paymentRows=new[]{("Verified payments",p.VerifiedPayments,p.VerifiedPaymentAmount),
                ("Pending payments",p.PendingPayments,p.PendingPaymentAmount),
                ("Rejected payments",p.RejectedPayments,0m),
                ("Fully refunded payments",p.RefundedPayments,0m),
                ("Reversed payments",p.ReversedPayments,0m),
                ("Refunded amount",0,p.RefundAmount),("Unapplied advance balance",0,p.AdvanceBalance)};
            for(var i=0;i<paymentRows.Length;i++)
            {
                var row=i+9; var item=paymentRows[i]; sheet.Cell(row,1).Value=item.Item1;
                sheet.Cell(row,2).Value=item.Item2; sheet.Cell(row,3).Value=item.Item3;
                sheet.Cell(row,3).Style.NumberFormat.Format="#,##0.00;[Red]-#,##0.00";
            }
            sheet.SheetView.FreezeRows(1); sheet.RangeUsed()?.SetAutoFilter();
        }
        else if(!paymentAnalyticsAvailable)
        {
            var sheet=workbook.Worksheets.Add("Invoices and payments");
            sheet.Cell(1,1).Value="Available"; sheet.Cell(1,2).Value=false;
            sheet.Cell(2,1).Value="Reason"; sheet.Cell(2,2).Value="bounded_finance_history_exceeded";
        }

        if(packagePerformanceAvailable && packagePerformance is not null)
        {
            var sheet=workbook.Worksheets.Add("Package invoice performance");
            var labels=new[]{"Historical package version","Invoice count","Invoiced","Allocated payments","Credits","Outstanding"};
            for(var column=0;column<labels.Length;column++) { sheet.Cell(1,column+1).Value=labels[column]; sheet.Cell(1,column+1).Style.Font.Bold=true; }
            for(var i=0;i<packagePerformance.Count;i++)
            {
                var item=packagePerformance[i]; var row=i+2; sheet.Cell(row,1).Value=item.PackageVersion;
                sheet.Cell(row,2).Value=item.InvoiceCount; sheet.Cell(row,3).Value=item.Invoiced;
                sheet.Cell(row,4).Value=item.AllocatedPayments; sheet.Cell(row,5).Value=item.Credits; sheet.Cell(row,6).Value=item.Outstanding;
                for(var column=3;column<=6;column++) sheet.Cell(row,column).Style.NumberFormat.Format="#,##0.00;[Red]-#,##0.00";
            }
            sheet.SheetView.FreezeRows(1); sheet.RangeUsed()?.SetAutoFilter();
        }
        else if(!packagePerformanceAvailable)
        {
            var sheet=workbook.Worksheets.Add("Package invoice performance");
            sheet.Cell(1,1).Value="Available"; sheet.Cell(1,2).Value=false;
            sheet.Cell(2,1).Value="Reason"; sheet.Cell(2,2).Value="membership_or_finance_permission_or_history_unavailable";
        }

        if(forecastAvailable && forecast is not null)
        {
            var sheet=workbook.Worksheets.Add("30-day exposure");
            sheet.Cell(1,1).Value="As of"; sheet.Cell(1,2).Value=forecast.AsOf.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(2,1).Value="Through"; sheet.Cell(2,2).Value=forecast.Through.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(3,1).Value="Eligible renewable memberships"; sheet.Cell(3,2).Value=forecast.EligibleRenewals;
            sheet.Cell(4,1).Value="Potential renewal at stored package price"; sheet.Cell(4,2).Value=forecast.PotentialRenewalAtStoredPlanPrice;
            sheet.Cell(5,1).Value="Invoices due"; sheet.Cell(5,2).Value=forecast.ScheduledInvoices;
            sheet.Cell(6,1).Value="Outstanding invoice balance due"; sheet.Cell(6,2).Value=forecast.ScheduledInvoiceBalance;
            sheet.Cell(7,1).Value="Ambiguous active memberships excluded"; sheet.Cell(7,2).Value=forecast.AmbiguousMemberships;
            sheet.Cell(8,1).Value="Renewal assumption";
            sheet.Cell(8,2).Value="Each eligible member renews once at stored package version price; not guaranteed revenue.";
            sheet.Cell(9,1).Value="Invoice basis";
            sheet.Cell(9,2).Value="Actual due dates and current ledger allocations.";
            sheet.Cell(1,2).Style.DateFormat.Format="yyyy-mm-dd"; sheet.Cell(2,2).Style.DateFormat.Format="yyyy-mm-dd";
            sheet.Cell(4,2).Style.NumberFormat.Format="#,##0.00;[Red]-#,##0.00";
            sheet.Cell(6,2).Style.NumberFormat.Format="#,##0.00;[Red]-#,##0.00";
        }
        else if(!forecastAvailable)
        {
            var sheet=workbook.Worksheets.Add("30-day exposure");
            sheet.Cell(1,1).Value="Available"; sheet.Cell(1,2).Value=false;
            sheet.Cell(2,1).Value="Reason"; sheet.Cell(2,2).Value="membership_or_finance_permission_or_history_unavailable";
        }

        if(attendance is { } heat)
        {
            var sheet=workbook.Worksheets.Add("Attendance heatmap");
            var labels=new[]{"ISO weekday (Monday=1)","Local hour","Entry observations","Unique members"};
            for(var i=0;i<labels.Length;i++) { sheet.Cell(1,i+1).Value=labels[i]; sheet.Cell(1,i+1).Style.Font.Bold=true; }
            for(var day=1;day<=7;day++) for(var hour=0;hour<24;hour++)
            {
                var row=2+(day-1)*24+hour;
                var cell=heat.ByWeekdayHour.SingleOrDefault(x=>x.IsoDay==day && x.Hour==hour);
                sheet.Cell(row,1).Value=day; sheet.Cell(row,2).Value=hour;
                sheet.Cell(row,3).Value=cell?.RecordedEntries??0; sheet.Cell(row,4).Value=cell?.UniqueMembers??0;
            }
            sheet.SheetView.FreezeRows(1); sheet.RangeUsed()?.SetAutoFilter();
        }

        if(timeSlots is { } slots)
        {
            var sheet=workbook.Worksheets.Add("Time-slot usage");
            sheet.Cell(1,1).Value="Available"; sheet.Cell(1,2).Value=slots.Available;
            sheet.Cell(2,1).Value="Unavailable reason"; sheet.Cell(2,2).Value=slots.UnavailableReason??"";
            sheet.Cell(3,1).Value="Attributed entry observations"; sheet.Cell(3,2).Value=slots.AttributedObservations;
            sheet.Cell(5,1).Value="Slot ID"; sheet.Cell(5,2).Value="Name"; sheet.Cell(5,3).Value="Full day";
            sheet.Cell(5,4).Value="Assigned members at period end"; sheet.Cell(5,5).Value="Entry observations";
            sheet.Cell(5,6).Value="Unique members"; sheet.Range(5,1,5,6).Style.Font.Bold=true;
            for(var i=0;i<slots.Slots.Length;i++)
            {
                var item=slots.Slots[i]; var row=i+6;
                sheet.Cell(row,1).Value=item.Slot.ToString("D"); sheet.Cell(row,2).Value=item.Name;
                sheet.Cell(row,3).Value=item.FullDay; sheet.Cell(row,4).Value=item.AssignedMembers;
                sheet.Cell(row,5).Value=item.EntryObservations; sheet.Cell(row,6).Value=item.UniqueMembers;
            }
            sheet.SheetView.FreezeRows(5); sheet.Range(5,1,Math.Max(5,slots.Slots.Length+5),6).SetAutoFilter();
        }

        foreach(var sheet in workbook.Worksheets) sheet.Columns().AdjustToContents(10,48);
        using var output=new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }
}
