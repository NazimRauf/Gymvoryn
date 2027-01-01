using System.Diagnostics;
using Gymvoryn.Application.Reporting;
using Xunit.Abstractions;

namespace Gymvoryn.Tests.Reporting;

/// <summary>
/// Reproducible synthetic microbenchmark for the pure attendance aggregation builder.
/// It does not measure the API, database, browser, or dashboard runtime.
/// </summary>
public sealed class AttendanceAnalyticsMicrobenchmarkTests(ITestOutputHelper output)
{
    private const int FactCount = 24_000;
    private const int WarmupCount = 3;
    private const int SampleCount = 9;

    [Fact]
    public void ReportsMedianElapsedTimeAndAllocationForSyntheticFacts()
    {
        var result = ManagedBenchmarkRunner.Run(
            nameof(AttendanceAnalyticsMicrobenchmarkTests),
            RunBenchmark);

        output.WriteLine(ManagedBenchmarkRunner.ToJson(result));
        Assert.True(result.Succeeded, result.ToDiagnosticText());
    }

    private void RunBenchmark()
    {
        var range = new AnalyticsRange(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        var facts = CreateFacts(range);

        // Warm up JIT and generic/LINQ paths before measurements. Input construction is
        // deliberately outside the timed region so the result covers aggregation only.
        for (var i = 0; i < WarmupCount; i++)
        {
            var warmup = AttendanceTimeAnalyticsBuilder.Build(range, facts);
            AssertCorrect(warmup, facts);
        }

        var elapsedMilliseconds = new double[SampleCount];
        var allocatedBytes = new long[SampleCount];
        var results = new AttendanceTimeAnalytics[SampleCount];

        for (var i = 0; i < SampleCount; i++)
        {
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            var started = Stopwatch.GetTimestamp();
            results[i] = AttendanceTimeAnalyticsBuilder.Build(range, facts);
            elapsedMilliseconds[i] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            allocatedBytes[i] = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        }

        // Correctness assertions are outside the timed interval.
        foreach (var result in results)
            AssertCorrect(result, facts);

        output.WriteLine($"Synthetic facts: {facts.Length:N0}; warmups: {WarmupCount}; samples: {SampleCount}.");
        output.WriteLine($"AttendanceTimeAnalyticsBuilder median elapsed: {Median(elapsedMilliseconds):F3} ms per call.");
        output.WriteLine($"AttendanceTimeAnalyticsBuilder median thread allocations: {Median(allocatedBytes):N0} bytes per call.");
        output.WriteLine("Scope: in-memory aggregation only; excludes API, database, browser, dashboard, and startup costs.");
    }

    private static AnalyticsVisit[] CreateFacts(AnalyticsRange range)
    {
        var facts = new AnalyticsVisit[FactCount];
        for (var i = 0; i < facts.Length; i++)
        {
            var memberNumber = i % 1_000;
            var member = Guid.Parse($"00000000-0000-0000-0000-{memberNumber:D12}");
            var operation = Guid.Parse($"00000000-0000-0000-0001-{i:D12}");
            var day = range.From.AddDays(i % range.Days);
            var confirmed = i % 4 != 0;
            int? localHour = i % 10 == 0 ? null : i % 24;
            facts[i] = new AnalyticsVisit(operation, member, day, confirmed, localHour);
        }

        return facts;
    }

    private static void AssertCorrect(AttendanceTimeAnalytics result, IReadOnlyCollection<AnalyticsVisit> facts)
    {
        var confirmed = facts.Where(x => x.ConfirmedEntry).ToArray();
        var timed = confirmed.Where(x => x.LocalHour.HasValue).ToArray();

        Assert.Equal(confirmed.Length, result.RecordedEntries);
        Assert.Equal(confirmed.Select(x => x.Member).Distinct().Count(), result.UniqueMembers);
        Assert.Equal(timed.Length, result.ByHour.Sum(x => x.RecordedEntries));
        Assert.Equal(confirmed.Length, result.ByWeekday.Sum(x => x.RecordedEntries));
        Assert.Equal(timed.Length, result.ByWeekdayHour.Sum(x => x.RecordedEntries));
        Assert.Equal(24, result.ByHour.Length);
        Assert.Equal(7, result.ByWeekday.Length);
        Assert.Equal(168, result.ByWeekdayHour.Length);
        Assert.Equal(6, result.ByHour.Count(x => x.RecordedEntries == 0));

        var expectedPeakHour = result.ByHour
            .OrderByDescending(x => x.RecordedEntries)
            .ThenBy(x => x.Hour)
            .First().Hour;
        Assert.Equal(expectedPeakHour, result.PeakHour);
    }

    private static double Median(double[] values)
    {
        var sorted = (double[])values.Clone();
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private static long Median(long[] values)
    {
        var sorted = (long[])values.Clone();
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }
}
