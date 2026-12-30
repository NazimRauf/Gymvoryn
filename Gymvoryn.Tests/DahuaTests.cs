using Gymvoryn.Devices.Core;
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

    [Fact]
    public async Task ReplayConflictsAndMissingHistoryAreExplicit()
    {
        var feed = new SyntheticDahuaFeed(Guid.NewGuid(), SyntheticProfile.DahuaTerminal, 1);
        var scan = new Scan("one", "unknown", new(2026,1,1), Direction.In);
        feed.Emit(scan);
        feed.Emit(scan);
        Assert.Throws<InvalidDataException>(() => feed.Emit(scan with { User="different" }));
        Assert.Throws<InvalidOperationException>(() => feed.Emit(scan with { EventId="two" }));
        await Assert.ThrowsAsync<InvalidDataException>(() => feed.CatchUp(new TestJournal { PositionValue=2 }, default));
        var journal = new TestJournal();
        Assert.Equal(1, await feed.CatchUp(journal, default));
        Assert.Equal(1, feed.RejectedCount);
        var observation = AttendanceObservation.Normalize(new(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),feed.Identity.Device),
            Assert.Single(journal.Events), DateTimeOffset.UtcNow, TimeZoneInfo.Utc, TimeZoneInfo.Utc, null, true);
        Assert.Equal(Review.UnknownUser, observation.Status);
        Assert.True(observation.Simulated);
    }

    [Theory]
    [InlineData("HTTP")]
    [InlineData("NetSDK")]
    public void LogicalControllerUsesSharedPolicyAndBoundHistory(string protocol)
    {
        var port = new DahuaPort("ASC1202B", protocol);
        Assert.True(port.Profile.SupportsPlanning(protocol));
        Assert.False(port.Profile.SupportsPlanning("ISAPI"));
        Assert.Throws<NotSupportedException>(() => new DahuaPort("ASA1222E",protocol).CreateSyntheticPanel(Guid.NewGuid()));
        var scope = new DeviceScope(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
        var member = Guid.NewGuid();
        var wall = new DateTime(2026,1,2,1,0,0);
        var group = new AccessGroup("Night","", [1], member,null,null,new(2026,1,1),new(2026,2,1),
            true,false,[new(4,1320,120)],[new(2026,1,9)]);
        var plan = new AccessPlan(Guid.NewGuid(),scope.Branch,scope.Installation,scope.Device,2,
            [new(1,"Main","Studio",1,2,true)],[group]);
        Assert.True(plan.Valid(port.Profile));
        Assert.False((plan with {Doors=[plan.Doors[0] with {Exit=9}]}).Valid(port.Profile));
        Assert.True(group.Open(wall));
        Assert.False(group.Open(wall.AddDays(7)));
        foreach (var reason in new[]{"eligible","no_membership","payment_unverified"})
            Assert.Equal(reason,plan.Evaluate(scope.Branch,member,null,1,"Studio",wall,reason));
        var panel = port.CreateSyntheticPanel(scope.Device,1);
        var item = new PanelEvent(scope.Device,1,1,"one",wall,AccessSignal.Granted,"42");
        var now = DateTimeOffset.UtcNow;
        panel.Emit(item,now);
        panel.Emit(item,now);
        Assert.Single(panel.Read(0,100));
        Assert.Throws<InvalidDataException>(() => panel.Read(2,1));
        Assert.Throws<InvalidDataException>(() => panel.Emit(item with {Controller=Guid.NewGuid()},now));
        Assert.Throws<InvalidDataException>(() => panel.Emit(item with {Signal=AccessSignal.Entry},now));
        Assert.Throws<InvalidOperationException>(() => panel.Emit(item with {EventId="two"},now));
        PanelObservation Observe(AccessSignal signal,int reader,Guid? mapped) =>
            PanelObservation.Normalize(scope,plan,item with {Signal=signal, Reader=reader},mapped,TimeZoneInfo.Utc,now);
        Assert.False(Observe(AccessSignal.Granted,1,member).AttendanceCandidate);
        Assert.Equal("unmapped",Observe(AccessSignal.Entry,1,null).Review);
        Assert.True(Observe(AccessSignal.Entry,1,member).AttendanceCandidate);
        Assert.Equal("reader",Observe(AccessSignal.Exit,1,member).Review);
        Assert.Equal("recorded",Observe(AccessSignal.Exit,2,member).Review);
        var progress = new PermissionProgress(plan.Version);
        Assert.Throws<InvalidDataException>(() => progress.Move(1,PermissionStep.Processing));
        foreach(var step in new[]{PermissionStep.Processing,PermissionStep.Delivered,PermissionStep.Acknowledged,PermissionStep.Completed})
            progress = progress.Move(2,step);
        Assert.Equal(2,progress.Verified);
        Assert.Empty(port.Capabilities);
    }

    [Fact]
    public async Task SubscribersPageIndependentlyWithoutRepeatingOldScans()
    {
        var feed = new SyntheticDahuaFeed(Guid.NewGuid(), SyntheticProfile.DahuaTerminal);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var first = feed.SubscribeAsync(stop.Token).GetAsyncEnumerator();
        await using var second = feed.SubscribeAsync(stop.Token).GetAsyncEnumerator();
        for (var i = 0; i < 101; i++)
        {
            var a = first.MoveNextAsync().AsTask();
            var b = second.MoveNextAsync().AsTask();
            var scan = new Scan(i.ToString(), "fixture", new(2026,1,1), Direction.In);
            feed.Emit(scan);
            Assert.True(await a);
            Assert.True(await b);
            Assert.Equal(scan, first.Current);
            Assert.Equal(scan, second.Current);
        }
        var waiting = first.MoveNextAsync().AsTask();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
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
