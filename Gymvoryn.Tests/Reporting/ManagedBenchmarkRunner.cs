using System.Diagnostics;
using System.Text.Json;

namespace Gymvoryn.Tests.Reporting;

/// <summary>
/// Runs managed benchmark work without allowing an operation exception to escape the
/// benchmark boundary. The result is suitable for CI output and preserves a non-zero
/// exit code for callers that wrap it in a command-line entry point.
/// </summary>
internal static class ManagedBenchmarkRunner
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static ManagedBenchmarkResult Run(string operation, Action action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(action);

        var started = Stopwatch.GetTimestamp();
        try
        {
            action();
            return new ManagedBenchmarkResult(
                operation,
                Succeeded: true,
                ExitCode: 0,
                ElapsedMilliseconds: Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                ErrorType: null,
                ErrorMessage: null,
                ErrorHResult: null,
                ErrorStack: null);
        }
        catch (Exception exception)
        {
            return new ManagedBenchmarkResult(
                operation,
                Succeeded: false,
                ExitCode: 1,
                ElapsedMilliseconds: Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                ErrorType: exception.GetType().FullName,
                ErrorMessage: exception.Message,
                ErrorHResult: $"0x{exception.HResult:X8}",
                ErrorStack: exception.StackTrace);
        }
    }

    public static string ToJson(ManagedBenchmarkResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return JsonSerializer.Serialize(result, JsonOptions);
    }
}

internal sealed record ManagedBenchmarkResult(
    string Operation,
    bool Succeeded,
    int ExitCode,
    double ElapsedMilliseconds,
    string? ErrorType,
    string? ErrorMessage,
    string? ErrorHResult,
    string? ErrorStack)
{
    public string ToDiagnosticText() => Succeeded
        ? $"Benchmark '{Operation}' completed in {ElapsedMilliseconds:F3} ms."
        : $"Benchmark '{Operation}' failed after {ElapsedMilliseconds:F3} ms: " +
          $"{ErrorType}: {ErrorMessage} (HRESULT {ErrorHResult}). Review the captured stack trace and verify the runtime, inputs, and required resources.";
}
