using System.Text.Json;
using Gymvoryn.Infrastructure.Identity;

namespace Gymvoryn.Tests.Reporting;

public sealed class SavedReportPreferenceTests
{
    private static SavedReportCommand Input(string range = "custom", DateOnly? from = null, DateOnly? to = null,
        string comparison = "previous-equivalent") =>
        new(" Monthly Finance ", "business", [Guid.NewGuid()], range, from, to, comparison,
            "PKR", "xlsx", JsonDocument.Parse("{}" ).RootElement.Clone());

    [Fact]
    public void ValidPreferenceNormalizesNameAndBranchOrder()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var value = SavedReportRules.Validate(Input() with
        {
            Branches = [second, first],
            From = new DateOnly(2026, 1, 1),
            To = new DateOnly(2026, 1, 31)
        });

        Assert.Equal("Monthly Finance", value.Name);
        Assert.Equal(new[] { first, second }.Order().ToArray(), value.Branches);
        Assert.Equal("previous-equivalent", value.Comparison);
    }

    [Fact]
    public void PreferenceRejectsDuplicateBranchesAndOversizedParameters()
    {
        var branch = Guid.NewGuid();
        Assert.Throws<InvalidInput>(() => SavedReportRules.Validate(Input() with
        {
            Branches = [branch, branch],
            From = new DateOnly(2026, 1, 1),
            To = new DateOnly(2026, 1, 31)
        }));

        var oversized = JsonDocument.Parse("{\"value\":\"" + new string('x', 17_000) + "\"}").RootElement.Clone();
        Assert.Throws<InvalidInput>(() => SavedReportRules.Validate(Input() with
        {
            Parameters = oversized,
            From = new DateOnly(2026, 1, 1),
            To = new DateOnly(2026, 1, 31)
        }));
    }

    [Fact]
    public void SavedParametersAreValidatedAsTheCurrentEmptySummaryContract()
    {
        using var whitespace = JsonDocument.Parse("{   }");
        var value = SavedReportRules.Validate(Input() with
        {
            From = new DateOnly(2026, 1, 1),
            To = new DateOnly(2026, 1, 31),
            Parameters = whitespace.RootElement.Clone()
        });
        Assert.Equal("{}", value.Parameters.GetRawText());

        using var unsupported = JsonDocument.Parse("{\"sections\":[\"finance\"]}");
        Assert.Throws<InvalidInput>(() => SavedReportRules.Validate(Input() with
        {
            From = new DateOnly(2026, 1, 1),
            To = new DateOnly(2026, 1, 31),
            Parameters = unsupported.RootElement.Clone()
        }));

        using var array = JsonDocument.Parse("[]");
        Assert.Throws<InvalidInput>(() => SavedReportRules.Validate(Input() with
        {
            From = new DateOnly(2026, 1, 1),
            To = new DateOnly(2026, 1, 31),
            Parameters = array.RootElement.Clone()
        }));
    }

    [Fact]
    public void SavedPreferenceSupportsManyDistinctAuthorizedBranchesAtRuleBoundary()
    {
        var branches = Enumerable.Range(0, 32).Select(_ => Guid.NewGuid()).ToArray();
        var valid = SavedReportRules.Validate(Input() with
        {
            Branches = branches,
            From = new DateOnly(2026, 1, 1),
            To = new DateOnly(2026, 1, 31)
        });
        Assert.Equal(32, valid.Branches.Length);
        Assert.Equal(branches.Order().ToArray(), valid.Branches);

        Assert.Throws<InvalidInput>(() => SavedReportRules.Validate(Input() with
        {
            Branches = [.. branches, Guid.NewGuid()],
            From = new DateOnly(2026, 1, 1),
            To = new DateOnly(2026, 1, 31)
        }));
    }

    [Fact]
    public void BranchTimezoneAcceptsKnownZoneAndRejectsUnknownZone()
    {
        Assert.Equal("Asia/Karachi", BranchTimeZone.Validate(" Asia/Karachi "));
        Assert.Null(BranchTimeZone.Validate(""));
        Assert.Throws<InvalidInput>(() => BranchTimeZone.Validate("Mars/Olympus"));
    }

    [Fact]
    public void DateRangesResolveCalendarBoundariesAndLeapYear()
    {
        var today = new DateOnly(2028, 3, 1);
        Assert.Equal((new DateOnly(2028, 2, 1), new DateOnly(2028, 2, 29)),
            SavedReportRules.Resolve("last-month", today, null, null));
        Assert.Equal((new DateOnly(2028, 2, 1), today),
            SavedReportRules.Resolve("last-30-days", today, null, null));
        Assert.Equal((new DateOnly(2028, 2, 28), new DateOnly(2028, 3, 5)),
            SavedReportRules.Resolve("custom", today, new DateOnly(2028, 2, 28), new DateOnly(2028, 3, 5)));
    }

    [Fact]
    public void ScheduleUsesTimezoneAndClampsMonthlyDay()
    {
        var monthly = new SavedReportScheduleCommand("monthly", new TimeOnly(9, 30), "UTC",
            null, 31, true);
        Assert.Equal(new DateTimeOffset(2028, 2, 29, 9, 30, 0, TimeSpan.Zero),
            SavedReportScheduleRules.Next(monthly, new DateTimeOffset(2028, 2, 1, 0, 0, 0, TimeSpan.Zero)));

        var weekly = new SavedReportScheduleCommand("weekly", new TimeOnly(9, 0), "Asia/Karachi",
            1, null, true);
        Assert.Equal(new DateTimeOffset(2026, 12, 28, 4, 0, 0, TimeSpan.Zero),
            SavedReportScheduleRules.Next(weekly, new DateTimeOffset(2026, 12, 27, 0, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void ScheduleRejectsInvalidCadenceTimezoneAndAttempts()
    {
        var valid = new SavedReportScheduleCommand("daily", new TimeOnly(9, 0), "UTC", null, null, true);
        Assert.Throws<InvalidInput>(() => SavedReportScheduleRules.Validate(valid with { Cadence = "hourly" }));
        Assert.Throws<InvalidInput>(() => SavedReportScheduleRules.Validate(valid with { TimeZone = "No/Such_Zone" }));
        Assert.Throws<InvalidInput>(() => SavedReportScheduleRules.Validate(valid with { MaxAttempts = 6 }));
        Assert.Throws<InvalidInput>(() => SavedReportScheduleRules.Validate(valid with { Weekday = 1 }));
    }

    [Fact]
    public void ScheduledReportRetryBackoffIsBoundedAndMonotonic()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), ReportRetryPolicy.Delay(5, 1));
        Assert.Equal(TimeSpan.FromMinutes(10), ReportRetryPolicy.Delay(5, 2));
        Assert.Equal(TimeSpan.FromMinutes(20), ReportRetryPolicy.Delay(5, 3));
        Assert.Equal(TimeSpan.FromMinutes(60), ReportRetryPolicy.Delay(60, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReportRetryPolicy.Delay(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReportRetryPolicy.Delay(5, 6));
        Assert.True(ReportRetryPolicy.ShouldRetry(3, 1));
        Assert.False(ReportRetryPolicy.ShouldRetry(3, 3));
        Assert.False(ReportRetryPolicy.ShouldRetry(3, 1, permanent: true));
        Assert.False(ReportRetryPolicy.ShouldRetry(0, 1));
    }

    [Fact]
    public async Task ScheduledWorkerRejectsTheOrdinaryCloudRuntimeIdentity()
    {
        var store = new IdentityStore(new StoreSettings(false,
            "Host=localhost;Username=gym_cloud", null, "Host=localhost;Username=gym_cloud"));
        await Assert.ThrowsAsync<AuthDenied>(() => store.RunReportWorker(Guid.NewGuid(), Guid.NewGuid(),
            _ => Task.FromResult(true), CancellationToken.None));
    }
}
