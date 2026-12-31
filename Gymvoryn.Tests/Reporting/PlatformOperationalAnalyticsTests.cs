using Gymvoryn.Domain.Organizations;
using Gymvoryn.Infrastructure.Identity;

namespace Gymvoryn.Tests.Reporting;

public sealed class PlatformOperationalAnalyticsTests
{
    [Fact]
    public void InstallationQuotaExcludesRevokedAndReplacedRegistrations()
    {
        var result = PlatformOperationalAnalytics.SummarizeInstallations([
            InstallationStatus.Active,
            InstallationStatus.Suspended,
            InstallationStatus.Pending,
            InstallationStatus.Revoked,
            InstallationStatus.Replaced
        ]);

        Assert.Equal(1, result.Active);
        Assert.Equal(2, result.Inactive);
        Assert.Equal(1, result.Revoked);
        Assert.Equal(1, result.Replaced);
        Assert.Equal(3, result.QuotaUsed);
    }

    [Fact]
    public void InstallationQuotaIsZeroWhenThereAreNoQuotaConsumingStatuses()
    {
        var result = PlatformOperationalAnalytics.SummarizeInstallations([
            InstallationStatus.Revoked,
            InstallationStatus.Replaced
        ]);

        Assert.Equal(0, result.QuotaUsed);
    }

    [Fact]
    public void TrendSeriesIncludesEmptyMonthsWithoutInventingEvents()
    {
        var result = PlatformOperationalAnalytics.Months(
            [new PlatformMonth(new DateOnly(2026, 1, 1), 2), new PlatformMonth(new DateOnly(2026, 3, 1), 4)],
            new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31));

        Assert.Collection(result,
            x => { Assert.Equal(new DateOnly(2026, 1, 1), x.Month); Assert.Equal(2, x.Count); },
            x => { Assert.Equal(new DateOnly(2026, 2, 1), x.Month); Assert.Equal(0, x.Count); },
            x => { Assert.Equal(new DateOnly(2026, 3, 1), x.Month); Assert.Equal(4, x.Count); });
    }
}
