using Gymvoryn.Application.Updates;
using Gymvoryn.Infrastructure.Identity;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gymvoryn.Tests.Updates;

public sealed class UpdateLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AppliesOnlyVerifiedNewerPackageAfterVerifiedBackupAndHealthCheck()
    {
        var f = new Fixture();
        var result = await f.Lifecycle().DiscoverAndApplyAsync(f.Operation, "1.2.0", "worker-a", f.Discovery);

        Assert.True(result.Accepted);
        Assert.Equal(UpdateLifecycleStatus.Completed, result.Record!.Status);
        Assert.Equal(1, f.Backup.Calls);
        Assert.Equal(1, f.Services.StopCalls);
        Assert.Equal(1, f.Services.StartCalls);
        Assert.Equal(1, f.Installer.InstallCalls);
        Assert.Equal(0, f.Installer.RollbackCalls);
        Assert.Equal("backup-ok", result.Record.BackupId);
    }

    [Fact]
    public async Task RejectsDowngradeBeforeCreatingPersistentOperation()
    {
        var f = new Fixture(version: "1.1.9");
        var result = await f.Lifecycle().DiscoverAndApplyAsync(f.Operation, "1.2.0", "worker-a", f.Discovery);

        Assert.False(result.Accepted);
        Assert.Equal("downgrade_or_version_invalid", result.Code);
        Assert.Null(await f.Store.GetAsync(f.Operation, default));
        Assert.Equal(0, f.Stager.Calls);
    }

    [Fact]
    public async Task RejectsPackageMismatchBeforeBackupOrInstaller()
    {
        var f = new Fixture();
        f.Stager.Sha256 = new string('B', 64);
        var result = await f.Lifecycle().DiscoverAndApplyAsync(f.Operation, "1.2.0", "worker-a", f.Discovery);

        Assert.False(result.Accepted);
        Assert.Equal("verified_package_mismatch", result.Code);
        Assert.Equal(UpdateLifecycleStatus.Failed, result.Record!.Status);
        Assert.Equal(0, f.Backup.Calls);
        Assert.Equal(0, f.Installer.InstallCalls);
        Assert.Equal(0, f.Services.StopCalls);
    }

    [Fact]
    public async Task BackupFailurePreventsServiceStopAndInstallerHandoff()
    {
        var f = new Fixture();
        f.Backup.Throw = true;
        var result = await f.Lifecycle().DiscoverAndApplyAsync(f.Operation, "1.2.0", "worker-a", f.Discovery);

        Assert.False(result.Accepted);
        Assert.Equal("update_dependency_failed", result.Code);
        Assert.Equal(0, f.Services.StopCalls);
        Assert.Equal(0, f.Installer.InstallCalls);
    }

    [Fact]
    public async Task FutureBackupVerificationTimestampFailsClosed()
    {
        var f = new Fixture();
        f.Backup.VerifiedAtUtc = Now.AddTicks(1);

        var result = await f.Lifecycle().DiscoverAndApplyAsync(f.Operation, "1.2.0", "worker-a", f.Discovery);

        Assert.False(result.Accepted);
        Assert.Equal("backup_not_verified", result.Code);
        Assert.Equal(0, f.Services.StopCalls);
        Assert.Equal(0, f.Installer.InstallCalls);
    }

    [Fact]
    public async Task FailedUpgradeRollsBackApplicationOnlyAndLeavesDatabaseUntouched()
    {
        var f = new Fixture();
        f.Installer.ThrowOnInstall = true;
        f.Health.HealthyVersions.Add("1.2.0");
        var result = await f.Lifecycle().DiscoverAndApplyAsync(f.Operation, "1.2.0", "worker-a", f.Discovery);

        Assert.False(result.Accepted);
        Assert.Equal("update_rolled_back_database_unchanged", result.Code);
        Assert.Equal(UpdateLifecycleStatus.RolledBack, result.Record!.Status);
        Assert.Equal(1, f.Installer.RollbackCalls);
        Assert.Equal(1, f.Services.StartCalls);
    }

    [Fact]
    public async Task InterruptedInstallerHandoffUsesPersistedLeaseStateForRecovery()
    {
        var f = new Fixture();
        f.Installer.ThrowOnInstall = true;
        f.Installer.ThrowCancellation = true;
        using var interrupted = new CancellationTokenSource();
        interrupted.Cancel();
        var result = await f.Lifecycle().DiscoverAndApplyAsync(f.Operation, "1.2.0", "worker-a", f.Discovery,
            interrupted.Token);

        Assert.False(result.Accepted);
        Assert.Equal(UpdateLifecycleStatus.RolledBack, result.Record!.Status);
        Assert.Equal("install_interrupted", result.Record.FailureCode);
        Assert.Equal(1, f.Installer.RollbackCalls);
    }

    [Fact]
    public async Task SameOperationCannotBeClaimedConcurrentlyByAnotherWorker()
    {
        var f = new Fixture();
        var created = f.CreateRecord();
        Assert.True(await f.Store.TryCreateAsync(created, default));
        Assert.True(await f.Store.TryAcquireLeaseAsync(f.Operation, "worker-a", Now, TimeSpan.FromMinutes(5), default));
        Assert.False(await f.Store.TryAcquireLeaseAsync(f.Operation, "worker-a", Now, TimeSpan.FromMinutes(5), default));
        Assert.False(await f.Store.TryAcquireLeaseAsync(f.Operation, "worker-b", Now, TimeSpan.FromMinutes(5), default));
    }

    [Fact]
    public async Task DuplicateOfferCannotCreateSecondOperation()
    {
        var f = new Fixture();
        Assert.True(await f.Store.TryCreateAsync(f.CreateRecord(), default));
        var duplicate = f.CreateRecord() with { OperationId = Guid.NewGuid() };
        Assert.False(await f.Store.TryCreateAsync(duplicate, default));
    }

    [Fact]
    public async Task RejectsRollbackWhenPriorApplicationIsIncompatibleWithDatabase()
    {
        var f = new Fixture();
        f.Rollback.Compatible = false;
        var result = await f.Lifecycle().DiscoverAndApplyAsync(f.Operation, "1.2.0", "worker-a", f.Discovery);
        Assert.False(result.Accepted);
        Assert.Equal("unsafe_database_rollback_rejected", result.Code);
        Assert.Equal(0, f.Services.StopCalls);
        Assert.Equal(0, f.Installer.InstallCalls);
        Assert.Equal(0, f.Installer.RollbackCalls);
    }

    [Fact]
    public async Task HostedWorkerRecoversStagedOperationWhenFeedIsUnavailable()
    {
        var f = new Fixture();
        var staged = f.CreateRecord() with
        {
            PackageSha256 = f.Offer.Manifest.PackageSha256,
            PackageLength = f.Offer.Manifest.PackageLength,
            PackagePath = "C:\\protected\\staged.gvu",
            Status = UpdateLifecycleStatus.Staged
        };
        Assert.True(await f.Store.TryCreateAsync(staged, default));

        var discovery = new UnavailableDiscovery();
        var worker = new UpdateLifecycleWorker(f.Lifecycle(), f.Store, discovery,
            TimeProvider.System, NullLogger<UpdateLifecycleWorker>.Instance, "worker-a", "1.2.0", true,
            TimeSpan.FromSeconds(15));
        await worker.StartAsync(default);
        try
        {
            await Task.WhenAll(f.Store.Completed.Task, discovery.FailureObserved.Task)
                .WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(1, f.Installer.InstallCalls);
            Assert.Equal(1, f.Backup.Calls);
            Assert.Equal(1, discovery.Calls);
            Assert.Equal(UpdateLifecycleStatus.Completed, (await f.Store.GetAsync(f.Operation, default))!.Status);
        }
        finally { await worker.StopAsync(new CancellationTokenSource(TimeSpan.FromSeconds(2)).Token); }
    }

    [Fact]
    public async Task DisabledHostedWorkerDoesNotDiscoverOrResumeOperations()
    {
        var f = new Fixture();
        Assert.True(await f.Store.TryCreateAsync(f.CreateRecord(), default));
        var discovery = new CountingDiscovery(f.Offer);
        var worker = new UpdateLifecycleWorker(f.Lifecycle(), f.Store, discovery, TimeProvider.System,
            NullLogger<UpdateLifecycleWorker>.Instance, "worker-a", "1.2.0", false, TimeSpan.FromSeconds(15));

        await worker.StartAsync(default);
        await worker.StopAsync(default);

        Assert.Equal(0, discovery.Calls);
        Assert.Equal(0, f.Stager.Calls);
        Assert.Equal(UpdateLifecycleStatus.Discovered, (await f.Store.GetAsync(f.Operation, default))!.Status);
    }

    private sealed class Fixture
    {
        internal readonly Guid Operation = Guid.NewGuid();
        internal readonly Guid OfferId = Guid.NewGuid();
        internal readonly FakeStore Store = new();
        internal readonly FakeStager Stager = new();
        internal readonly FakeBackup Backup = new();
        internal readonly FakeServices Services = new();
        internal readonly FakeInstaller Installer = new();
        internal readonly FakeHealth Health = new();
        internal readonly FakeRollbackCompatibility Rollback = new();
        internal readonly AuthenticatedUpdateOffer Offer;
        internal FakeDiscovery Discovery => new(Offer);

        internal Fixture(string version = "1.3.0")
        {
            var manifest = new SignedUpdateManifest(1, "Gymvoryn", version, "1.2.0", null,
                "windows-x64", 42, new string('A', 64), "synthetic-key", Now.AddMinutes(-2), Now.AddDays(1), "synthetic-signature");
            Offer = new(OfferId, manifest, new Uri("https://updates.example.test/package.msi"), "synthetic-authenticated-feed");
            Stager.Sha256 = manifest.PackageSha256;
            Stager.Version = version;
            Stager.Length = manifest.PackageLength;
            Installer.Previous = new("1.2.0", new string('B', 64), "C:\\protected\\previous.msi", "schema-v1");
        }

        internal UpdateLifecycle Lifecycle() => new(Store, Stager, Backup, Services, Installer, Health, Rollback,
            new FixedTimeProvider(Now));

        internal UpdateLifecycleRecord CreateRecord() => new(Operation, Offer.OfferId, Offer.Manifest, Offer.PackageUri,
            "1.2.0", Offer.Manifest.Version, null, null, null, null, null, null, null, null,
            UpdateLifecycleStatus.Discovered, Now, 0, null, null);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeDiscovery(AuthenticatedUpdateOffer offer) : IAuthenticatedUpdateDiscovery
    {
        public Task<AuthenticatedUpdateOffer?> DiscoverAsync(CancellationToken cancellationToken) => Task.FromResult<AuthenticatedUpdateOffer?>(offer);
    }

    private sealed class CountingDiscovery(AuthenticatedUpdateOffer offer) : IAuthenticatedUpdateDiscovery
    {
        internal int Calls;
        public Task<AuthenticatedUpdateOffer?> DiscoverAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<AuthenticatedUpdateOffer?>(offer);
        }
    }

    private sealed class UnavailableDiscovery : IAuthenticatedUpdateDiscovery
    {
        internal int Calls;
        internal TaskCompletionSource<bool> FailureObserved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<AuthenticatedUpdateOffer?> DiscoverAsync(CancellationToken cancellationToken) =>
            DiscoverUnavailableAsync();

        private Task<AuthenticatedUpdateOffer?> DiscoverUnavailableAsync()
        {
            Calls++;
            FailureObserved.TrySetResult(true);
            return Task.FromException<AuthenticatedUpdateOffer?>(new IOException("synthetic feed unavailable"));
        }
    }

    private sealed class FakeStore : IUpdateLifecycleStore
    {
        private readonly Dictionary<Guid, UpdateLifecycleRecord> rows = [];
        internal TaskCompletionSource<bool> Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<UpdateLifecycleRecord?> GetAsync(Guid operationId, CancellationToken cancellationToken) =>
            Task.FromResult(rows.GetValueOrDefault(operationId));

        public Task<IReadOnlyList<UpdateLifecycleRecord>> GetResumableAsync(int maximum, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UpdateLifecycleRecord>>(rows.Values.Where(x =>
                x.Status is not (UpdateLifecycleStatus.Completed or UpdateLifecycleStatus.RolledBack or UpdateLifecycleStatus.Failed))
                .Take(maximum).ToArray());

        public Task<IReadOnlyList<UpdateLifecycleRecord>> ListRecoverableAsync(int maximumCount,
            CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<UpdateLifecycleRecord>>(rows.Values
            .Where(x => x.Status is not (UpdateLifecycleStatus.Completed or UpdateLifecycleStatus.RolledBack or UpdateLifecycleStatus.Failed))
            .OrderBy(x => x.UpdatedAtUtc).Take(maximumCount).ToArray());

        public Task<bool> TryCreateAsync(UpdateLifecycleRecord record, CancellationToken cancellationToken)
        {
            if (rows.ContainsKey(record.OperationId) || rows.Values.Any(x => x.OfferId == record.OfferId)) return Task.FromResult(false);
            rows.Add(record.OperationId, record);
            return Task.FromResult(true);
        }

        public Task<bool> TryAcquireLeaseAsync(Guid operationId, string workerId, DateTimeOffset nowUtc,
            TimeSpan duration, CancellationToken cancellationToken)
        {
            if (!rows.TryGetValue(operationId, out var row) ||
                row.LeaseUntilUtc is { } until && until > nowUtc)
                return Task.FromResult(false);
            rows[operationId] = row with { LeaseOwner = workerId, LeaseUntilUtc = nowUtc.Add(duration) };
            return Task.FromResult(true);
        }

        public Task<bool> TrySaveAsync(UpdateLifecycleRecord record, int expectedRevision, string workerId,
            CancellationToken cancellationToken)
        {
            if (!rows.TryGetValue(record.OperationId, out var current) || current.Revision != expectedRevision ||
                current.LeaseOwner != workerId || record.Revision != expectedRevision + 1)
                return Task.FromResult(false);
            rows[record.OperationId] = record;
            if (record.Status == UpdateLifecycleStatus.Completed) Completed.TrySetResult(true);
            return Task.FromResult(true);
        }

        public Task ReleaseLeaseAsync(Guid operationId, string workerId, CancellationToken cancellationToken)
        {
            if (rows.TryGetValue(operationId, out var row) && row.LeaseOwner == workerId)
                rows[operationId] = row with { LeaseOwner = null, LeaseUntilUtc = null };
            return Task.CompletedTask;
        }
    }

    private sealed class FakeStager : IVerifiedUpdatePackageStager
    {
        internal string Version = "1.3.0";
        internal string Sha256 = new('A', 64);
        internal long Length = 42;
        internal int Calls;

        public Task<VerifiedUpdatePackage> StageAndVerifyAsync(Guid operationId, AuthenticatedUpdateOffer offer,
            CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new VerifiedUpdatePackage(Version, Sha256, Length, "C:\\protected\\stage.gvu"));
        }

        public Task<VerifiedUpdatePackage?> RevalidateStagedAsync(UpdateLifecycleRecord record,
            CancellationToken cancellationToken) => Task.FromResult<VerifiedUpdatePackage?>(record.PackagePath is null
                ? null : new(record.TargetVersion, record.PackageSha256!, record.PackageLength!.Value, record.PackagePath));
    }

    private sealed class FakeBackup : IVerifiedUpdateBackupGate
    {
        internal int Calls;
        internal bool Throw;
        internal DateTimeOffset VerifiedAtUtc = Now;
        public Task<VerifiedUpdateBackup> CreateAndVerifyAsync(Guid operationId, CancellationToken cancellationToken)
        {
            Calls++;
            if (Throw) throw new IOException("synthetic backup fault");
            return Task.FromResult(new VerifiedUpdateBackup("backup-ok", VerifiedAtUtc));
        }
    }

    private sealed class FakeServices : IUpdateServiceCoordinator
    {
        internal int StopCalls;
        internal int StartCalls;
        public Task StopAsync(CancellationToken cancellationToken) { StopCalls++; return Task.CompletedTask; }
        public Task StartAsync(CancellationToken cancellationToken) { StartCalls++; return Task.CompletedTask; }
    }

    private sealed class FakeInstaller : IUpdateInstallerHandoff
    {
        internal VerifiedRollbackPackage Previous = null!;
        internal int InstallCalls;
        internal int RollbackCalls;
        internal bool ThrowOnInstall;
        internal bool ThrowCancellation;
        public Task<VerifiedRollbackPackage?> CaptureVerifiedCurrentInstallerAsync(Guid operationId, CancellationToken cancellationToken) =>
            Task.FromResult<VerifiedRollbackPackage?>(Previous);
        public Task<VerifiedRollbackPackage?> RevalidateRollbackPackageAsync(UpdateLifecycleRecord record, CancellationToken cancellationToken) =>
            Task.FromResult<VerifiedRollbackPackage?>(record.PreviousPackagePath == Previous.ProtectedPath ? Previous : null);
        public Task InstallVerifiedAsync(VerifiedUpdatePackage package, CancellationToken cancellationToken)
        {
            InstallCalls++;
            if (ThrowCancellation) throw new OperationCanceledException(cancellationToken);
            if (ThrowOnInstall) throw new IOException("synthetic installer fault");
            return Task.CompletedTask;
        }
        public Task RollbackApplicationOnlyAsync(VerifiedRollbackPackage package, CancellationToken cancellationToken)
        {
            Assert.Equal(Previous, package);
            RollbackCalls++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeHealth : IUpdateHealthCheck
    {
        internal HashSet<string> HealthyVersions { get; } = ["1.3.0", "1.2.0"];
        public Task<bool> IsHealthyAsync(string expectedVersion, CancellationToken cancellationToken) =>
            Task.FromResult(HealthyVersions.Contains(expectedVersion));
    }

    private sealed class FakeRollbackCompatibility : IUpdateRollbackCompatibility
    {
        internal bool Compatible = true;
        public Task<bool> CanRunPreviousApplicationAsync(VerifiedRollbackPackage package, CancellationToken cancellationToken) =>
            Task.FromResult(Compatible);
    }
}
