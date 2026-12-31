using Gymvoryn.Infrastructure.Identity;

namespace Gymvoryn.Tests.Reporting;

public sealed class ScheduledReportFormatTests
{
    [Theory]
    [InlineData("csv")]
    [InlineData("xlsx")]
    [InlineData("pdf")]
    public void SchedulerAcceptsPersistedSupportedFormats(string format) =>
        Assert.True(ScheduledReportFormatRules.IsSupported(format));

    [Theory]
    [InlineData("html")]
    [InlineData("exe")]
    [InlineData("")]
    [InlineData(null)]
    public void SchedulerRejectsUnrecognizedOrUnsafeFormats(string? format) =>
        Assert.False(ScheduledReportFormatRules.IsSupported(format));
}
