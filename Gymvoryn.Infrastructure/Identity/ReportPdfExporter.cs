using System.Globalization;
using System.Text.Json;
using Gymvoryn.Application.Reporting;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>Renders a bounded, authorized report response. Inputs must already have passed report authorization.</summary>
internal static class ReportPdfExporter
{
    private const int MaximumRows = 366;
    private const int MaximumPages = 16;
    private const int RowsPerPage = 27;
    private const int MaximumBytes = 8 * 1024 * 1024;
    private static readonly object FontGate = new();
    private static bool _fontResolverEnabled;

    internal static byte[] Create(string gymName, string branchName, Guid branch, AnalyticsRange range,
        string currency, DateTimeOffset generatedAt, JsonElement report, IReadOnlyList<string>? filters = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(gymName) || gymName.Length > 150 || branch == Guid.Empty ||
            string.IsNullOrWhiteSpace(currency) || currency.Length != 3 || range.To < range.From)
            throw new ArgumentException("Invalid report metadata.");

        var rows = ReadRows(report);
        if (rows.Count > MaximumRows) throw new InvalidDataException("Report exceeds the supported PDF row limit.");
        var pageCount = Math.Max(1, (rows.Count + RowsPerPage - 1) / RowsPerPage);
        if (pageCount > MaximumPages) throw new InvalidDataException("Report exceeds the supported PDF page limit.");

        EnableWindowsFontResolver();
        using var document = new PdfDocument();
        document.Info.Title = $"{gymName} Business Report";
        document.Info.Subject = $"{range.From:yyyy-MM-dd} to {range.To:yyyy-MM-dd}";
        document.Info.Creator = "Gymvoryn";
        var regular = new XFont("Arial", 9, XFontStyleEx.Regular);
        var bold = new XFont("Arial", 9, XFontStyleEx.Bold);
        var title = new XFont("Arial", 17, XFontStyleEx.Bold);
        var headerFill = XBrushes.LightGray;

        for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = document.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            var graphics = XGraphics.FromPdfPage(page);
            const double left = 38;
            const double right = 38;
            const double width = 595.28 - left - right;
            graphics.DrawString("GYMVORYN", title, XBrushes.DarkSlateBlue, new XPoint(left, 42));
            graphics.DrawString("BUSINESS REPORT", bold, XBrushes.DarkSlateGray, new XPoint(left, 61));
            graphics.DrawString(Clip(gymName, 90), bold, XBrushes.Black, new XPoint(left, 83));
            graphics.DrawString($"Branch: {Clip(string.IsNullOrWhiteSpace(branchName) ? branch.ToString("D") : branchName, 90)}",
                regular, XBrushes.Black, new XPoint(left, 99));
            graphics.DrawString($"Period: {range.From:yyyy-MM-dd} to {range.To:yyyy-MM-dd}  |  Currency: {currency}",
                regular, XBrushes.Black, new XPoint(left, 115));
            graphics.DrawString($"Generated: {generatedAt:yyyy-MM-dd HH:mm} UTC", regular, XBrushes.Black,
                new XPoint(left, 131));
            var filterText = filters is { Count: > 0 } ? string.Join("; ", filters.Take(8).Select(x => Clip(x, 100))) : "None";
            graphics.DrawString($"Applied filters: {Clip(filterText, 180)}", regular, XBrushes.Black,
                new XPoint(left, 147));

            if (pageIndex == 0) DrawSummary(graphics, report, currency, left, 172, width, regular, bold);
            var tableTop = pageIndex == 0 ? 315 : 172;
            DrawTableHeader(graphics, left, tableTop, width, bold, headerFill);
            var first = pageIndex * RowsPerPage;
            var last = Math.Min(rows.Count, first + RowsPerPage);
            for (var i = first; i < last; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var y = tableTop + 18 + (i - first) * 17;
                if ((i - first) % 2 == 1)
                    graphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(248, 249, 252)), left, y - 12, width, 17);
                DrawRow(graphics, rows[i], left, y, width, regular);
            }
            graphics.DrawLine(XPens.LightGray, left, 805, 595.28 - right, 805);
            graphics.DrawString("Gymvoryn  |  Report values follow the applied access permissions.", regular,
                XBrushes.DimGray, new XPoint(left, 821));
            graphics.DrawString($"Page {pageIndex + 1} of {pageCount}", regular, XBrushes.DimGray,
                new XPoint(595.28 - right - 70, 821));
            graphics.Dispose();
        }

        using var output = new MemoryStream();
        document.Save(output, closeStream: false);
        if (output.Length > MaximumBytes) throw new InvalidDataException("Generated PDF exceeds the supported size limit.");
        return output.ToArray();
    }

    private static void EnableWindowsFontResolver()
    {
        if (_fontResolverEnabled) return;
        lock (FontGate)
        {
            if (_fontResolverEnabled) return;
            // Gymvoryn's current desktop deployment runs on Windows. The OS font is resolved locally
            // and embedded by PDFsharp; no font file is redistributed by the application.
            PdfSharp.Fonts.GlobalFontSettings.UseWindowsFontsUnderWindows = true;
            _fontResolverEnabled = true;
        }
    }

    private static List<DailyRow> ReadRows(JsonElement report)
    {
        if (!report.TryGetProperty("daily", out var daily) || daily.ValueKind != JsonValueKind.Array)
            return [];
        var result = new List<DailyRow>();
        foreach (var item in daily.EnumerateArray())
        {
            if (result.Count > MaximumRows) break;
            result.Add(new(
                ReadText(item, "day"), ReadNumber(item, "newMembers"), ReadNumber(item, "confirmedEntries"),
                ReadNumber(item, "uniqueMembers"), ReadMoney(item, "collections"), ReadMoney(item, "income"),
                ReadMoney(item, "expenses")));
        }
        return result;
    }

    private static void DrawSummary(XGraphics g, JsonElement report, string currency, double x, double y,
        double width, XFont regular, XFont bold)
    {
        g.DrawString("Summary", bold, XBrushes.DarkSlateBlue, new XPoint(x, y));
        var finance = report.TryGetProperty("finance", out var f) && f.ValueKind == JsonValueKind.Object ? f : default;
        var members = report.TryGetProperty("members", out var m) && m.ValueKind == JsonValueKind.Object ? m : default;
        var attendance = report.TryGetProperty("attendance", out var a) && a.ValueKind == JsonValueKind.Object ? a : default;
        var labels = new[]
        {
            ("Net collections", ReadDecimal(finance, "collections")),
            ("Operating expenses", ReadDecimal(finance, "expenses")),
            ("Management operating result", ReadDecimal(finance, "managementOperatingResult"))
        };
        var colWidth = width / labels.Length;
        for (var i = 0; i < labels.Length; i++)
        {
            var cx = x + i * colWidth;
            g.DrawRectangle(XBrushes.AliceBlue, cx, y + 7, colWidth - 7, 39);
            g.DrawString(labels[i].Item1, regular, XBrushes.Black, new XPoint(cx + 7, y + 22));
            g.DrawString(labels[i].Item2 is { } amount ? $"{currency} {amount.ToString("N2", CultureInfo.InvariantCulture)}" : "Unavailable",
                bold, XBrushes.DarkSlateBlue, new XPoint(cx + 7, y + 38));
        }
        var info = $"Members: {ReadText(members, "registered") ?? "Unavailable"} registered  |  " +
                   $"Active: {ReadText(members, "active") ?? "Unavailable"}  |  " +
                   $"Eligible entry observations: {ReadText(attendance, "confirmedEntries") ?? "Unavailable"}  |  " +
                   $"Unique visiting members: {ReadText(attendance, "uniqueVisitors") ?? "Unavailable"}";
        g.DrawString(Clip(info, 180), regular, XBrushes.Black, new XPoint(x, y + 62));

        var memberships = report.TryGetProperty("memberships", out var membership) && membership.ValueKind == JsonValueKind.Object
            ? membership : default;
        var membershipInfo = "Memberships: " +
            $"active {ReadText(memberships, "active") ?? "Unavailable"}, frozen {ReadText(memberships, "frozen") ?? "Unavailable"}, " +
            $"suspended {ReadText(memberships, "suspended") ?? "Unavailable"}, expired {ReadText(memberships, "expired") ?? "Unavailable"}, " +
            $"expiring in 30 days {ReadText(memberships, "expiringWithin30Days") ?? "Unavailable"}, " +
            $"30-day retention {ReadText(memberships, "retentionRateWithin30Days") ?? "Unavailable"}%";
        g.DrawString(Clip(membershipInfo, 180), regular, XBrushes.Black, new XPoint(x, y + 82));

        var timeSlots = report.TryGetProperty("timeSlots", out var slots) && slots.ValueKind == JsonValueKind.Object ? slots : default;
        var slotCount = timeSlots.ValueKind == JsonValueKind.Object && timeSlots.TryGetProperty("slots", out var slotRows) && slotRows.ValueKind == JsonValueKind.Array
            ? slotRows.GetArrayLength() : 0;
        var attendanceInfo = $"Attendance provenance: recorded eligible observations; peak local hour " +
            $"{ReadText(attendance, "peakHour") ?? "Unavailable"}:00; logical slots with data {slotCount}";
        g.DrawString(Clip(attendanceInfo, 180), regular, XBrushes.Black, new XPoint(x, y + 98));

        var receivables = finance.ValueKind == JsonValueKind.Object && finance.TryGetProperty("receivables", out var aging) &&
            aging.ValueKind == JsonValueKind.Object ? aging : default;
        var current = AgingTotal(receivables, "current");
        var late = AgingTotal(receivables, "days1To30") + AgingTotal(receivables, "days31To60") +
                   AgingTotal(receivables, "days61To90") + AgingTotal(receivables, "over90");
        var agingAvailable = receivables.ValueKind == JsonValueKind.Object && receivables.TryGetProperty("available", out var available) &&
            available.ValueKind == JsonValueKind.True;
        var receivableInfo = agingAvailable
            ? $"Receivables: current {currency} {current.ToString("N2", CultureInfo.InvariantCulture)}; " +
              $"past due {currency} {late.ToString("N2", CultureInfo.InvariantCulture)}"
            : "Receivable aging: Unavailable";
        g.DrawString(Clip(receivableInfo, 180), regular, XBrushes.Black, new XPoint(x, y + 114));

        var comparison = report.TryGetProperty("comparison", out var period) && period.ValueKind == JsonValueKind.Object
            ? period : default;
        if(comparison.ValueKind==JsonValueKind.Object && comparison.TryGetProperty("available",out var availableComparison) &&
            availableComparison.ValueKind==JsonValueKind.True && comparison.TryGetProperty("metrics",out var metricRows) &&
            metricRows.ValueKind==JsonValueKind.Object)
        {
            var rendered=metricRows.EnumerateObject().Take(2).Select(item=>
            {
                var currentValue=ReadDecimal(item.Value,"current"); var previousValue=ReadDecimal(item.Value,"previous");
                var change=ReadDecimal(item.Value,"absoluteChange");
                return $"{item.Name}: {currentValue?.ToString("N2",CultureInfo.InvariantCulture)??"Unavailable"} vs " +
                    $"{previousValue?.ToString("N2",CultureInfo.InvariantCulture)??"Unavailable"} ("+
                    $"{change?.ToString("+0.00;-0.00;0.00",CultureInfo.InvariantCulture)??"Unavailable"})";
            });
            var equalDuration=comparison.TryGetProperty("equalDuration",out var sameLength) && sameLength.ValueKind==JsonValueKind.True;
            var duration=equalDuration?"equal days":
                $"different durations ({ReadText(comparison,"currentDays")} vs {ReadText(comparison,"previousDays")} days; daily average)";
            g.DrawString(Clip($"Period comparison ({duration}): "+string.Join("; ",rendered),180),regular,XBrushes.Black,new XPoint(x,y+132));
        }
        else if(comparison.ValueKind==JsonValueKind.Object)
            g.DrawString("Period comparison: unavailable for selected dates or historical data.",regular,
                XBrushes.DimGray,new XPoint(x,y+132));
    }

    private static decimal AgingTotal(JsonElement aging, string bucket) =>
        aging.ValueKind == JsonValueKind.Object && aging.TryGetProperty(bucket, out var item) &&
        item.ValueKind == JsonValueKind.Object ? ReadDecimal(item, "outstanding") ?? 0 : 0;

    private static void DrawTableHeader(XGraphics g, double x, double y, double width, XFont font, XBrush fill)
    {
        g.DrawRectangle(fill, x, y, width, 18);
        var columns = Columns(width);
        var headers = new[] { "Date", "New", "Entry obs.", "Unique", "Collections", "Other income", "Expenses" };
        for (var i = 0; i < headers.Length; i++)
            g.DrawString(headers[i], font, XBrushes.Black, new XPoint(x + columns[i].Offset + 3, y + 13));
    }

    private static void DrawRow(XGraphics g, DailyRow row, double x, double y, double width, XFont font)
    {
        var columns = Columns(width);
        var values = new[] { row.Day ?? "", row.NewMembers ?? "", row.Entries ?? "", row.Unique ?? "",
            row.Collections ?? "", row.Income ?? "", row.Expenses ?? "" };
        for (var i = 0; i < values.Length; i++)
            g.DrawString(Clip(values[i], i == 0 ? 12 : 16), font, XBrushes.Black,
                new XPoint(x + columns[i].Offset + 3, y));
    }

    private static (double Offset, double Width)[] Columns(double width)
    {
        var widths = new[] { .17, .08, .12, .09, .18, .18, .18 };
        var result = new (double, double)[widths.Length];
        var offset = 0d;
        for (var i = 0; i < widths.Length; i++) { result[i] = (offset, width * widths[i]); offset += result[i].Item2; }
        return result;
    }

    private static string? ReadText(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString() : null;
    private static string? ReadNumber(JsonElement e, string name) => ReadText(e, name);
    private static string? ReadMoney(JsonElement e, string name) =>
        decimal.TryParse(ReadText(e, name), NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? value.ToString("N2", CultureInfo.InvariantCulture) : null;
    private static decimal? ReadDecimal(JsonElement e, string name) =>
        decimal.TryParse(ReadText(e, name), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
    private static string Clip(string value, int max) => value.Length <= max ? value : value[..Math.Max(0, max - 1)] + "…";
    private sealed record DailyRow(string? Day, string? NewMembers, string? Entries, string? Unique,
        string? Collections, string? Income, string? Expenses);
}
