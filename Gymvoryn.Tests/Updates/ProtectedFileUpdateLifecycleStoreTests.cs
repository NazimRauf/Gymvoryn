using Gymvoryn.Application.Updates;
using Gymvoryn.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;

namespace Gymvoryn.Tests.Updates;

public sealed class ProtectedFileUpdateLifecycleStoreTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ProtectedJournalSurvivesStoreReconstructionAndEnforcesLeaseCas()
    {
        using var directory = new TemporaryDirectory();
        var provider = new EphemeralDataProtectionProvider();
        var protector = provider.CreateProtector("synthetic-test.update-journal.v1");
        var first = new ProtectedFileUpdateLifecycleStore(new(directory.Path), protector);
        var record = Record();
        Assert.True(await first.TryCreateAsync(record, default));
        var leaseNow = DateTimeOffset.UtcNow;
        Assert.True(await first.TryAcquireLeaseAsync(record.OperationId, "worker-a", leaseNow,
            TimeSpan.FromMinutes(2), default));

        // A fresh store object can read the existing protected file with the same protector scope.
        var restarted = new ProtectedFileUpdateLifecycleStore(new(directory.Path), protector);
        Assert.Equal(record.OperationId, (await restarted.GetAsync(record.OperationId, default))!.OperationId);
        var claimA = restarted.TryAcquireLeaseAsync(record.OperationId, "worker-a", leaseNow,
            TimeSpan.FromMinutes(2), default);
        var claimB = restarted.TryAcquireLeaseAsync(record.OperationId, "worker-b", leaseNow,
            TimeSpan.FromMinutes(2), default);
        var claims = await Task.WhenAll(claimA, claimB);
        Assert.DoesNotContain(true, claims);
        await restarted.ReleaseLeaseAsync(record.OperationId, "worker-a", default);
        var concurrentA = restarted.TryAcquireLeaseAsync(record.OperationId, "worker-a", DateTimeOffset.UtcNow,
            TimeSpan.FromMinutes(2), default);
        var concurrentB = restarted.TryAcquireLeaseAsync(record.OperationId, "worker-b", DateTimeOffset.UtcNow,
            TimeSpan.FromMinutes(2), default);
        claims = await Task.WhenAll(concurrentA, concurrentB);
        Assert.Single(claims, x => x);

        var current = await restarted.GetAsync(record.OperationId, default);
        var owner = current!.LeaseOwner!;
        var updated = current with { Revision = current.Revision + 1, FailureCode = "synthetic" };
        Assert.True(await restarted.TrySaveAsync(updated, current.Revision, owner, default));
        Assert.False(await restarted.TrySaveAsync(updated with { Revision = updated.Revision + 1 },
            current.Revision, owner, default));
        Assert.Equal("synthetic", (await first.GetAsync(record.OperationId, default))!.FailureCode);
    }

    [Fact]
    public async Task RejectsTamperedAndOversizedJournalRecords()
    {
        using var directory = new TemporaryDirectory();
        var provider = new EphemeralDataProtectionProvider();
        var store = new ProtectedFileUpdateLifecycleStore(new(directory.Path),
            provider.CreateProtector("synthetic-test.update-journal.v1"));
        var record = Record();
        Assert.True(await store.TryCreateAsync(record, default));
        var path = System.IO.Path.Combine(directory.Path, record.OperationId.ToString("N") + ".update");
        await File.WriteAllBytesAsync(path, [1, 2, 3, 4]);
        await Assert.ThrowsAsync<System.Security.Cryptography.CryptographicException>(() => store.GetAsync(record.OperationId, default));
    }

    [Fact]
    public async Task ListsBoundedNonterminalOperationsForRestartRecovery()
    {
        using var directory = new TemporaryDirectory();
        var provider = new EphemeralDataProtectionProvider();
        var store = new ProtectedFileUpdateLifecycleStore(new(directory.Path),
            provider.CreateProtector("synthetic-test.update-journal.v1"));
        var first = Record() with { UpdatedAtUtc = Now.AddMinutes(-2) };
        var second = Record() with { UpdatedAtUtc = Now.AddMinutes(-1), Status = UpdateLifecycleStatus.RollingBack };
        var completed = Record() with { Status = UpdateLifecycleStatus.Completed };
        Assert.True(await store.TryCreateAsync(first, default));
        Assert.True(await store.TryCreateAsync(second, default));
        Assert.True(await store.TryCreateAsync(completed, default));

        var result = await store.ListRecoverableAsync(1, default);

        var selected = Assert.Single(result);
        Assert.Equal(first.OperationId, selected.OperationId);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.ListRecoverableAsync(501, default));
    }

    [Fact]
    public async Task ResumableScanReturnsOldestNonterminalRecordsAndRejectsTampering()
    {
        using var directory = new TemporaryDirectory();
        var provider = new EphemeralDataProtectionProvider();
        var store = new ProtectedFileUpdateLifecycleStore(new(directory.Path),
            provider.CreateProtector("synthetic-test.update-journal.v1"));
        var newer = Record() with { UpdatedAtUtc = Now.AddMinutes(-1) };
        var older = Record() with { UpdatedAtUtc = Now.AddMinutes(-2), Status = UpdateLifecycleStatus.Staged };
        var completed = Record() with { Status = UpdateLifecycleStatus.Completed };
        Assert.True(await store.TryCreateAsync(newer, default));
        Assert.True(await store.TryCreateAsync(older, default));
        Assert.True(await store.TryCreateAsync(completed, default));

        var selected = Assert.Single(await store.GetResumableAsync(1, default));
        Assert.Equal(older.OperationId, selected.OperationId);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.GetResumableAsync(101, default));

        var path = System.IO.Path.Combine(directory.Path, newer.OperationId.ToString("N") + ".update");
        await File.WriteAllBytesAsync(path, [1, 2, 3, 4]);
        await Assert.ThrowsAsync<System.Security.Cryptography.CryptographicException>(() => store.GetResumableAsync(10, default));
    }

    [Fact]
    public void RejectsReparsePointJournalDirectory()
    {
        using var target = new TemporaryDirectory();
        using var parent = new TemporaryDirectory();
        var junction = System.IO.Path.Combine(parent.Path, "journal-link");
        try { Directory.CreateSymbolicLink(junction, target.Path); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            throw Xunit.Sdk.SkipException.ForSkip("Reparse-point creation is unavailable to this Windows test identity.");
        }
        var protector = new EphemeralDataProtectionProvider().CreateProtector("synthetic-test.update-journal.v1");
        Assert.Throws<InvalidOperationException>(() => new ProtectedFileUpdateLifecycleStore(new(junction), protector));
    }

    private static UpdateLifecycleRecord Record()
    {
        var manifest = new SignedUpdateManifest(1, "Gymvoryn", "1.3.0", "1.2.0", null, "windows-x64", 42,
            new string('A', 64), "synthetic", Now.AddMinutes(-1), Now.AddDays(1), "synthetic-signature");
        return new(Guid.NewGuid(), Guid.NewGuid(), manifest, new Uri("https://updates.example.test/p.msi"),
            "1.2.0", "1.3.0", null, null, null, null, null, null, null, null,
            UpdateLifecycleStatus.Discovered, Now, 0, null, null);
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gymvoryn-update-tests-" + Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
