using System.Threading.Channels;
using Gymvoryn.Devices.Core;

namespace Gymvoryn.Devices.ZK.Pull;

public sealed record PullDiagnostics(TimeSpan? ClockOffset, TimeSpan? IngestionDelay,
    TimeSpan? ProcessingDelay, TimeSpan? SynchronizationDelay)
{
    public static PullDiagnostics Measure(DateTime? deviceWall, TimeZoneInfo zone,
        DateTimeOffset? sampled, AttendanceObservation observation,
        DateTimeOffset? persisted, DateTimeOffset? acknowledged)
    {
        TimeSpan? drift = null;
        if (deviceWall is { Kind: DateTimeKind.Unspecified } wall && sampled.HasValue &&
            !zone.IsAmbiguousTime(wall) && !zone.IsInvalidTime(wall))
            drift = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(wall, zone)) - sampled.Value;
        return new(drift, observation.ReceivedUtc - observation.EventUtc,
            persisted - observation.ReceivedUtc, acknowledged - persisted);
    }
}

// Managed handoff only. A full channel requires durable history reconciliation.
public sealed class LiveScanBuffer : IDisposable
{
    private readonly Channel<Scan> channel = Channel.CreateBounded<Scan>(new BoundedChannelOptions(128)
    {
        AllowSynchronousContinuations = false, SingleReader = true, FullMode = BoundedChannelFullMode.Wait
    });
    private int missed;
    public bool ReplayRequired => Volatile.Read(ref missed) != 0;
    public void Receive(Scan scan)
    {
        if (scan is null || !channel.Writer.TryWrite(scan)) Interlocked.Exchange(ref missed, 1);
    }
    public IAsyncEnumerable<Scan> Read(CancellationToken token) => channel.Reader.ReadAllAsync(token);
    public void Dispose() => channel.Writer.TryComplete();
}
