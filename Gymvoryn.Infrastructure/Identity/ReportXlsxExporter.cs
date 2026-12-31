using ClosedXML.Excel;
using Gymvoryn.Application.Reporting;

namespace Gymvoryn.Infrastructure.Identity;

internal static class ReportXlsxExporter
{
    public static byte[] Create(string gymName,Guid branch,AnalyticsRange range,string currency,
        BusinessAnalytics summary,FinancialAnalytics? finance,MembershipAnalytics? memberships,
        AttendanceTimeAnalytics? attendance,DateTimeOffset generatedAt)
    {
        using var workbook=new XLWorkbook();
        var overview=workbook.Worksheets.Add("Summary");
        overview.Cell(1,1).Value="Gymvoryn business report";
        overview.Cell(2,1).Value="Gym"; overview.Cell(2,2).Value=gymName;
        overview.Cell(3,1).Value="Authorized branch"; overview.Cell(3,2).Value=branch.ToString("D");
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
        }
        if(attendance is { } a)
        {
            overview.Cell(metricRow,1).Value="Recorded eligible entry observations"; overview.Cell(metricRow++,2).Value=a.RecordedEntries;
            overview.Cell(metricRow,1).Value="Unique members with observations"; overview.Cell(metricRow++,2).Value=a.UniqueMembers;
        }
        overview.Range(1,1,1,2).Merge().Style.Font.Bold=true;
        overview.SheetView.FreezeRows(1);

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

        foreach(var sheet in workbook.Worksheets) sheet.Columns().AdjustToContents(10,48);
        using var output=new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }
}
