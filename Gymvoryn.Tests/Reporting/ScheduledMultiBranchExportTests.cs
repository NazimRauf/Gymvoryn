using ClosedXML.Excel;
using Gymvoryn.Infrastructure.Identity;
using PdfSharp.Pdf.IO;
using System.Text;
using System.Text.Json;

namespace Gymvoryn.Tests.Reporting;

public sealed class ScheduledMultiBranchExportTests
{
    [Fact]
    public void CsvMergeAddsBranchIdentityToEveryDataLine()
    {
        var a=Guid.NewGuid(); var b=Guid.NewGuid();
        var bytes=ScheduledBusinessReportGenerator.CombineCsv([
            (a,new GeneratedScheduledReport(Encoding.UTF8.GetBytes("Date,Visits\r\n2026-12-01,2\r\n"),"text/csv","a.csv",false)),
            (b,new GeneratedScheduledReport(Encoding.UTF8.GetBytes("Date,Visits\r\n2026-12-01,3\r\n"),"text/csv","b.csv",false))]);
        var csv=Encoding.UTF8.GetString(bytes);
        Assert.StartsWith("Branch,Date,Visits",csv,StringComparison.Ordinal);
        Assert.Contains($"{a:D},2026-12-01,2",csv,StringComparison.Ordinal);
        Assert.Contains($"{b:D},2026-12-01,3",csv,StringComparison.Ordinal);
    }

    [Fact]
    public void XlsxMergeKeepsEveryBranchWorksheetAndTypedNumbers()
    {
        byte[] Make(int visits)
        {
            using var workbook=new XLWorkbook(); var sheet=workbook.Worksheets.Add("Summary");
            sheet.Cell(1,1).Value="Recorded eligible visits"; sheet.Cell(2,1).Value=visits;
            using var stream=new MemoryStream(); workbook.SaveAs(stream); return stream.ToArray();
        }
        var one=Guid.NewGuid(); var two=Guid.NewGuid();
        var bytes=ScheduledBusinessReportGenerator.CombineXlsx([
            (one,new GeneratedScheduledReport(Make(4),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","a.xlsx",false)),
            (two,new GeneratedScheduledReport(Make(7),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","b.xlsx",false))]);
        using var merged=new XLWorkbook(new MemoryStream(bytes));
        Assert.Equal(2,merged.Worksheets.Count);
        Assert.Equal(4,merged.Worksheet(1).Cell(2,1).GetValue<int>());
        Assert.Equal(7,merged.Worksheet(2).Cell(2,1).GetValue<int>());
    }

    [Fact]
    public void PdfMergeProducesAReadableDocumentWithAllSourcePages()
    {
        byte[] Make(string title)
        {
            using var json=JsonDocument.Parse(JsonSerializer.Serialize(new { title,daily=new[]{new {day="2026-12-01",visits=1}} }));
            return ReportPdfExporter.Create("Gym",title,Guid.NewGuid(),new(new(2026,12,1),new(2026,12,1)),"PKR",
                DateTimeOffset.UnixEpoch,json.RootElement);
        }
        var bytes=ScheduledBusinessReportGenerator.CombinePdf([
            (Guid.NewGuid(),new GeneratedScheduledReport(Make("Branch A"),"application/pdf","a.pdf",false)),
            (Guid.NewGuid(),new GeneratedScheduledReport(Make("Branch B"),"application/pdf","b.pdf",false))]);
        using var document=PdfReader.Open(new MemoryStream(bytes),PdfDocumentOpenMode.Import);
        Assert.True(document.PageCount>=2);
        Assert.StartsWith("%PDF-",Encoding.ASCII.GetString(bytes,0,5));
    }
}
