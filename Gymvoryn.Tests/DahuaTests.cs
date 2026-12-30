using Gymvoryn.Devices.Core;
using Gymvoryn.Devices.Core.Dahua;
using Gymvoryn.Devices.Core.Hikvision;
using Gymvoryn.Devices.Core.Dahua;

namespace Gymvoryn.Tests;

public class DahuaTests
{
    [Theory]
    [InlineData("HTTP", DahuaTransport.HttpCgi, DahuaState.DocumentationPending)]
    [InlineData("NetSDK", DahuaTransport.NetSdk, DahuaState.SdkUnavailable)]
    public async Task RegisteredCandidatesRemainUnavailable(string protocol, DahuaTransport transport, DahuaState state)
    {
        var candidates = DeviceCatalog.Profiles.Where(x => x.Vendor == "Dahua").ToArray();
        Assert.Equal(17, candidates.Length);
        foreach (var candidate in candidates)
        {
            var port = new DahuaPort(candidate.Model, protocol);
            Assert.Same(candidate, port.Profile);
            Assert.Equal(transport, port.Transport);
            Assert.Equal(state, port.Status);
            Assert.Empty(port.Capabilities);
            foreach (var action in Enum.GetValues<DeviceAction>())
                Assert.Equal(new DeviceReply(DeviceResult.Unsupported, false), await port.ExecuteAsync(new(action), default));
            Assert.Equal(DeviceResult.Unsupported, await port.SetEnabledAsync("fixture", true, default));
            Assert.Equal(DeviceResult.Unsupported, await port.RequestOnDeviceAsync("fixture", default, default));
        }
    }

    [Fact]
    public void VendorAndProtocolBoundaries()
    {
        foreach (var other in DeviceCatalog.Profiles.Where(x => x.Vendor != "Dahua"))
            Assert.Throws<ArgumentException>(() => new DahuaPort(other.Model, "NetSDK"));
        Assert.Throws<ArgumentException>(() => new DahuaPort("ASA1222EL", "HTTP/CGI"));
        Assert.Throws<ArgumentException>(() => new DahuaPort("ASA1222E", "ISAPI"));
        Assert.Throws<ArgumentException>(() => new HikvisionPort("ASA1222E", "ISAPI"));
        Assert.Equal(HikState.SdkUnavailable, new HikvisionPort("DS-K1A340", "HCNetSDK").Status);
    }

    [Fact]
    public async Task PersistedHttpRegistrationResolvesWithoutEnablingOperations()
    {
        // Registration stores HTTP. The adapter internally classifies the
        // candidate as HTTP/CGI while documented transport remains unavailable.
        var registrationProtocol = "HTTP";
        var adapter = new DahuaPort("ASA1222E", registrationProtocol);
        Assert.Equal(DahuaTransport.HttpCgi, adapter.Transport);
        Assert.Equal(DahuaState.DocumentationPending, adapter.Status);
        Assert.Empty(adapter.Capabilities);
        Assert.Equal(DeviceResult.Unsupported, (await adapter.ExecuteAsync(new(DeviceAction.Connect), default)).Result);
        Assert.Equal(DeviceResult.Unsupported, await adapter.SetEnabledAsync("fixture", true, default));
    }

    [Theory]
    [InlineData(SyntheticProfile.DahuaTerminal, DahuaSyntheticCategory.AttendanceTerminal)]
    [InlineData(SyntheticProfile.DahuaFaceTerminal, DahuaSyntheticCategory.FaceAccessTerminal)]
    [InlineData(SyntheticProfile.DahuaController, DahuaSyntheticCategory.MultiDoorController)]
    public void SyntheticIdentityIsExplicitlySynthetic(SyntheticProfile profile, DahuaSyntheticCategory category)
    {
        var feed = new SyntheticDahuaFeed(Guid.NewGuid(), profile);
        Assert.True(feed.Identity.Simulated);
        Assert.Equal(category, feed.Identity.Category);
        Assert.StartsWith("GYMVORYN-SIM-", feed.Identity.Model);
        Assert.Equal("GYMVORYN-SYNTHETIC-1", feed.Identity.Firmware);
        Assert.Empty(new DahuaPort("ASA1222E", "HTTP").Capabilities);
    }

    [Fact]
    public async Task SyntheticFeedPaginatesAndCommitsBeforeAdvancing()
    {
        var feed = new SyntheticDahuaFeed(Guid.NewGuid(), SyntheticProfile.DahuaController, capacity: 3);
        for (var i = 0; i < 3; i++) feed.Emit(new($"event-{i}", "fixture", new DateTime(2026, 12, 30, 10, i, 0), Direction.In, 1));
        var journal = new TestJournal();
        Assert.Equal(3, await feed.CatchUp(journal, default));
        Assert.Equal(3, journal.PositionValue);
        Assert.Equal(new[] { "event-0", "event-1", "event-2" }, journal.Events.Select(x => x.EventId));
        Assert.All(journal.Simulated, Assert.True);
    }

    [Fact]
    public async Task SyntheticFeedDoesNotAdvanceAfterInterruptedCommitAndFlagsOverflow()
    {
        var feed = new SyntheticDahuaFeed(Guid.NewGuid(), SyntheticProfile.DahuaTerminal, capacity: 1);
        feed.Emit(new("first", "fixture", new DateTime(2026, 12, 30, 10, 0, 0), Direction.In));
        Assert.Throws<InvalidOperationException>(() => feed.Emit(new("second", "fixture", new DateTime(2026, 12, 30, 10, 1, 0), Direction.In)));
        Assert.True(feed.OverflowDetected);
        var journal = new TestJournal { FailCommit = true };
        await Assert.ThrowsAsync<OperationCanceledException>(() => feed.CatchUp(journal, default));
        Assert.Equal(0, journal.PositionValue);
        journal.FailCommit = false;
        Assert.Equal(1, await feed.CatchUp(journal, default));
        Assert.False(feed.OverflowDetected);
    }

    private sealed class TestJournal : IPullJournal
    {
        public long PositionValue;
        public bool FailCommit;
        public List<Scan> Events { get; } = [];
        public List<bool> Simulated { get; } = [];
        public Task<long> Position(Guid device, CancellationToken token) => Task.FromResult(PositionValue);
        public Task Commit(Guid device, long expected, IReadOnlyList<Scan> page, bool simulated, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (FailCommit) throw new OperationCanceledException("synthetic interrupted persistence");
            if (expected != PositionValue) throw new InvalidOperationException("checkpoint conflict");
            Events.AddRange(page);
            Simulated.Add(simulated);
            PositionValue += page.Count;
            return Task.CompletedTask;
        }
    }
}
