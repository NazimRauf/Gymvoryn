using Gymvoryn.Devices.Core;
using Gymvoryn.Devices.ZK.Pull;
using System.Net;
using System.Runtime.InteropServices;

namespace Gymvoryn.Tests;

public class PullTests
{
    private static readonly PullSettings Config = new(Guid.NewGuid(), "F18", "fixture", "192.168.1.9",
        4444, "Asia/Karachi", 1, 10, 1);
    private static readonly IPEndPoint Endpoint = new(IPAddress.Parse(Config.Host), Config.Port);
    private static PullSession Session(IDevicePort port, bool simulated = true) =>
        new(Config, Config.Device, Endpoint, Config.Zone, port, simulated);

    private sealed class MemoryJournal : IPullJournal
    {
        public bool Interrupt;
        public long Offset;
        public Task<long> Position(Guid device, CancellationToken token) => Task.FromResult(Offset);
        public Task Commit(Guid device, long expected, IReadOnlyList<Scan> page, bool simulated, CancellationToken token)
        {
            Assert.True(simulated);
            Assert.Equal(Config.Device, device);
            Assert.Equal(Offset, expected);
            Assert.InRange(page.Count, 1, 100);
            if (Interrupt) throw new IOException();
            Offset += page.Count;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task UnavailableDoesNotAdvance()
    {
        var port = new StandalonePort();
        await using var session = Session(port, false);
        Assert.Equal(SdkState.Unavailable, port.Status);
        Assert.Equal(DeviceResult.Unsupported, await session.Poll(new MemoryJournal(), default));
        Assert.Null(session.LastContact);
        Assert.Equal(DeviceResult.Unsupported, await port.SetEnabledAsync("test", true, default));
        Assert.Equal(DeviceResult.Unsupported, await port.RequestOnDeviceAsync("test", Verification.Face, default));
    }

    [Fact]
    public void DiagnosticInputsCannotEnableSdk()
    {
        var arch = RuntimeInformation.ProcessArchitecture;
        Assert.Equal(SdkState.ArchitectureMismatch, StandalonePort.Assess("F18", arch == Architecture.X64 ? Architecture.X86 : Architecture.X64, true));
        Assert.Equal(SdkState.InitializationFailed, StandalonePort.Assess("F21", arch, false));
        Assert.Equal(SdkState.HardwareVerificationPending, StandalonePort.Assess("F22", arch, true));
        Assert.Equal(SdkState.UnsupportedDevice, StandalonePort.Assess("C3-100", arch, true));
        Assert.Equal(SdkState.DocumentationPending, StandalonePort.Assess("K40", arch, true));
    }

    [Fact]
    public void EndpointMustMatchScope()
    {
        Assert.Throws<InvalidDataException>(() => Config.Validate(Guid.NewGuid(), Endpoint, Config.Zone));
        Assert.Throws<InvalidDataException>(() => Config.Validate(Config.Device, Endpoint, "UTC"));
        Assert.Throws<InvalidDataException>(() => (Config with { Port = 80 }).Validate(Config.Device, Endpoint, Config.Zone));
        Assert.Throws<InvalidDataException>(() => (Config with { Host = "127.0.0.1" }).Validate(Config.Device,
            new(IPAddress.Loopback, Config.Port), Config.Zone));
    }

    [Fact]
    public async Task SyntheticInterruptedReadResumesAtCommittedBoundary()
    {
        var port = new DeviceSimulator();
        for (int i = 0; i < 101; i++) port.Emit(new(i.ToString(), "fixture", new(2026,1,1), Direction.In));
        var journal = new MemoryJournal { Interrupt = true };
        await using (var first = Session(port))
            await Assert.ThrowsAsync<IOException>(() => first.Poll(journal, default));
        Assert.Equal(LinkState.Disconnected, port.State);
        Assert.Equal(0, journal.Offset);
        journal.Interrupt = false;
        await using var next = Session(port);
        Assert.Equal(DeviceResult.Ok, await next.Poll(journal, default));
        Assert.Equal(100, journal.Offset);
        port.Restart();
        await next.Poll(journal, default);
        await next.Poll(journal, default);
        Assert.Equal(101, journal.Offset);
        Assert.NotNull(next.LastRead);
    }

    [Fact]
    public async Task ProductionRejectsSimulator()
    {
        await using var session = Session(new DeviceSimulator(), false);
        Assert.Equal(DeviceResult.Invalid, await session.Poll(new MemoryJournal(), default));
        Assert.Null(session.LastContact);
    }

    [Fact]
    public async Task ManagedCallbackOverflowRequiresReplay()
    {
        using var buffer = new LiveScanBuffer();
        var scan = new Scan("event", "fixture", new(2026,1,1), Direction.In);
        for (var i = 0; i < 128; i++) buffer.Receive(scan);
        Assert.False(buffer.ReplayRequired);
        buffer.Receive(scan);
        Assert.True(buffer.ReplayRequired);
        buffer.Dispose();
        var count = 0;
        await foreach (var item in buffer.Read(default)) { Assert.Equal(scan, item); count++; }
        Assert.Equal(128, count);
    }

    [Fact]
    public void DiagnosticsKeepDeviceWallTimeAndUnknownDelays()
    {
        var wall = new DateTime(2026, 1, 1, 5, 0, 3);
        var received = new DateTimeOffset(2026, 1, 1, 0, 0, 10, TimeSpan.Zero);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(Config.Zone);
        var observation = AttendanceObservation.Normalize(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Config.Device),
            new("event", "fixture", wall, Direction.In), received, zone, zone, null, true);
        var metrics = PullDiagnostics.Measure(wall, zone, received.AddSeconds(-10), observation, received.AddSeconds(1), null);
        Assert.Equal(TimeSpan.FromSeconds(3), metrics.ClockOffset);
        Assert.Equal(TimeSpan.FromSeconds(7), metrics.IngestionDelay);
        Assert.Equal(TimeSpan.FromSeconds(1), metrics.ProcessingDelay);
        Assert.Null(metrics.SynchronizationDelay);
        Assert.Equal(wall, observation.Original.WallTime);
    }

    [Fact]
    public async Task SlowFixtureDoesNotBlockPeer()
    {
        var slow = new DeviceSimulator { Delay = TimeSpan.FromSeconds(5) };
        await using var a = Session(slow);
        await using var b = Session(new DeviceSimulator());
        var pending = a.Poll(new MemoryJournal(), default);
        Assert.Equal(DeviceResult.Ok, await b.Poll(new MemoryJournal(), default));
        Assert.Equal(DeviceResult.Failed, await a.Poll(new MemoryJournal(), default));
        Assert.Equal(DeviceResult.Timeout, await pending);
        Assert.Null(a.LastRead);
    }
}
