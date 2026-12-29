using Gymvoryn.Devices.Core;
using Gymvoryn.Devices.ZK.Pull;
using Gymvoryn.Devices.ZK.Push;

namespace Gymvoryn.Tests;

public class DevicePortTests
{
    private static readonly DeviceScope Scope = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private static readonly Scan Entry = new("100", "25", new(2026, 12, 29, 0, 15, 0), Direction.In);

    [Fact]
    public async Task HardwareUnavailable()
    {
        foreach (IDevicePort port in new UnavailablePort[] { new StandalonePort(), new AttendancePushPort(), new AccessPushPort() })
            foreach (var op in Enum.GetValues<DeviceAction>())
                Assert.Equal(new DeviceReply(DeviceResult.Unsupported, false), await port.ExecuteAsync(new(op), default));
    }

    [Fact]
    public async Task ReplayableHistorySurvivesSimulatedRestart()
    {
        var port = new DeviceSimulator();
        port.Emit(Entry);
        port.Emit(Entry);
        port.Emit(Entry with { EventId = "101", Direction = Direction.Out });
        Assert.Equal(DeviceResult.Offline, (await port.ExecuteAsync(new(DeviceAction.History), default)).Result);
        await port.ExecuteAsync(new(DeviceAction.Connect), default);
        var first = await port.ExecuteAsync(new(DeviceAction.History, 0, 2), default);
        Assert.True(first.Simulated);
        Assert.Equal(new[] { Entry, Entry }, first.Events);
        port.Restart();
        port.Reachable = false;
        Assert.Equal(DeviceResult.Offline, (await port.ExecuteAsync(new(DeviceAction.Connect), default)).Result);
        port.Reachable = true;
        await port.ExecuteAsync(new(DeviceAction.Connect), default);
        Assert.Equal(Direction.Out, Assert.Single((await port.ExecuteAsync(new(DeviceAction.History, 2), default)).Events!).Direction);
        Assert.Equal(DeviceResult.Unsupported, (await port.ExecuteAsync(new(DeviceAction.Enroll), default)).Result);
    }

    [Fact]
    public async Task TimeoutAndCancellationAreDistinct()
    {
        var port = new DeviceSimulator { Delay = TimeSpan.FromSeconds(1), Timeout = TimeSpan.FromMilliseconds(20) };
        Assert.Equal(DeviceResult.Timeout, (await port.ExecuteAsync(new(DeviceAction.Connect), default)).Result);
        Assert.Equal(LinkState.Faulted, port.State);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => port.ExecuteAsync(new(DeviceAction.Connect), new(true)));
    }

    [Fact]
    public void HistoricalScanRetainsTimeAndUnknownUser()
    {
        var row = AttendanceObservation.Normalize(Scope, Entry, DateTimeOffset.UtcNow,
            TimeZoneInfo.FindSystemTimeZoneById("Asia/Karachi"), TimeZoneInfo.Utc, null, true);
        Assert.Equal(new DateOnly(2026, 12, 28), row.BusinessDate);
        Assert.Equal(Review.UnknownUser, row.Status);
        Assert.Equal(Entry, row.Original);
    }

    [Theory]
    [InlineData(3, 8, 2)]
    [InlineData(11, 1, 1)]
    public void AmbiguousOrMissingHourRequiresReview(int month, int day, int hour)
    {
        var scan = Entry with { WallTime = new(2026, month, day, hour, 30, 0) };
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var row = AttendanceObservation.Normalize(Scope, scan, DateTimeOffset.UtcNow, zone, zone, Guid.NewGuid(), true);
        Assert.Equal(Review.InvalidTime, row.Status);
        Assert.Null(row.EventUtc);
    }
}
