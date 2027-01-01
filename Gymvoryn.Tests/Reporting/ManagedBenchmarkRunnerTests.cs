namespace Gymvoryn.Tests.Reporting;

public sealed class ManagedBenchmarkRunnerTests
{
    [Fact]
    public void FailureIsCapturedAsActionableNonZeroResult()
    {
        var result = ManagedBenchmarkRunner.Run(
            "synthetic failing benchmark",
            () => throw new InvalidOperationException("synthetic dependency unavailable"));

        Assert.False(result.Succeeded);
        Assert.Equal(1, result.ExitCode);
        Assert.Equal(typeof(InvalidOperationException).FullName, result.ErrorType);
        Assert.Equal("synthetic dependency unavailable", result.ErrorMessage);
        Assert.NotNull(result.ErrorHResult);
        Assert.Contains("synthetic failing benchmark", result.ToDiagnosticText());
        Assert.Contains("synthetic dependency unavailable", ManagedBenchmarkRunner.ToJson(result));
    }

    [Fact]
    public void SuccessReturnsZeroExitCodeAndElapsedTime()
    {
        var result = ManagedBenchmarkRunner.Run("synthetic successful benchmark", static () => { });

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.ExitCode);
        Assert.True(result.ElapsedMilliseconds >= 0);
        Assert.Null(result.ErrorType);
    }
}
