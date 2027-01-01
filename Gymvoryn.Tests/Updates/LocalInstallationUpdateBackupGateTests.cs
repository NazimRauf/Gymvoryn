using Gymvoryn.Application.Updates;
using Gymvoryn.Backup;
using Gymvoryn.Infrastructure.Identity;
using System.Security.Cryptography;
using BackupSnapshot = Gymvoryn.Backup.Snapshot;

namespace Gymvoryn.Tests.Updates;

public sealed class LocalInstallationUpdateBackupGateTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2027-01-01T12:00:00Z");

    [Fact]
    public async Task PublishesThenReopensAndVerifiesCompleteEncryptedPreUpgradeBackup()
    {
        var storage = new FakeStorage();
        var source = new FakeSource(InstallationOwner(), complete: true);
        var operation = Guid.NewGuid();
        var gate = Gate(storage, source);

        var result = await gate.CreateAndVerifyAsync(operation, CancellationToken.None);

        Assert.Equal(operation.ToString("N"), result.BackupId);
        Assert.Equal(Now, result.VerifiedAtUtc);
        Assert.Equal(1, storage.PublishCalls);
        Assert.Equal(2, storage.VerifyCalls);
        Assert.Equal(Purpose.PreUpgrade, storage.Published!.Request.Purpose);
        Assert.Equal(source.Description, storage.Published.Request.Source);
    }

    [Fact]
    public async Task ReusesPreviouslyVerifiedArtifactAfterRestartWithoutPublishingDuplicate()
    {
        var storage = new FakeStorage();
        var source = new FakeSource(InstallationOwner(), complete: true);
        var operation = Guid.NewGuid();
        storage.Existing = ManifestFor(operation, source.Description, Purpose.PreUpgrade, Now.AddMinutes(-5));

        var result = await Gate(storage, source).CreateAndVerifyAsync(operation, CancellationToken.None);

        Assert.Equal(operation.ToString("N"), result.BackupId);
        Assert.Equal(0, storage.PublishCalls);
        Assert.Equal(1, storage.VerifyCalls);
    }

    [Theory]
    [InlineData(Purpose.Manual)]
    [InlineData(Purpose.Safety)]
    public async Task RejectsArtifactCreatedForWrongPurpose(Purpose purpose)
    {
        var storage = new FakeStorage();
        var source = new FakeSource(InstallationOwner(), complete: true);
        var operation = Guid.NewGuid();
        storage.AfterPublish = request => ManifestFor(request.Id, source.Description, purpose, Now);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            Gate(storage, source).CreateAndVerifyAsync(operation, CancellationToken.None));
    }

    [Fact]
    public async Task RejectsIncompleteDatabaseCoverageBeforePublishing()
    {
        var storage = new FakeStorage();
        var source = new FakeSource(InstallationOwner(), complete: false);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            Gate(storage, source).CreateAndVerifyAsync(Guid.NewGuid(), CancellationToken.None));

        Assert.Equal(0, storage.PublishCalls);
        Assert.Equal(0, storage.VerifyCalls);
    }

    [Fact]
    public async Task RejectsWrongInstallationOwnerFromVerifiedArtifact()
    {
        var storage = new FakeStorage();
        var source = new FakeSource(InstallationOwner(), complete: true);
        var operation = Guid.NewGuid();
        storage.AfterPublish = request => ManifestFor(request.Id,
            source.Description with { Owner = InstallationOwner() }, Purpose.PreUpgrade, Now);
        storage.OverrideVerifiedOwner = new Owner(Boundary.Installation, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        await Assert.ThrowsAnyAsync<Exception>(() =>
            Gate(storage, source).CreateAndVerifyAsync(operation, CancellationToken.None));
    }

    [Fact]
    public async Task RejectsTamperedManifestBetweenPublishAndVerification()
    {
        var storage = new FakeStorage { TamperAfterPublish = true };
        var source = new FakeSource(InstallationOwner(), complete: true);

        await Assert.ThrowsAnyAsync<Exception>(() =>
            Gate(storage, source).CreateAndVerifyAsync(Guid.NewGuid(), CancellationToken.None));
    }

    private static LocalInstallationUpdateBackupGate Gate(FakeStorage storage, FakeSource source) =>
        new(_ => storage, new FakeKeys(), _ => Task.FromResult<IBackupSource>(source), new FixedClock(Now));

    private static Owner InstallationOwner() =>
        new(Boundary.Installation, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    private static Manifest ManifestFor(Guid id, BackupSnapshot snapshot, Purpose purpose, DateTimeOffset created) =>
        new(1, new Request(id, purpose, snapshot, created), created, Guid.NewGuid(),
            "AES-256-GCM/HKDF-SHA256", 512, 768, new string('A', 64), "Encrypted");

    private sealed class FakeSource(Owner owner, bool complete) : IBackupSource
    {
        public BackupSnapshot Description { get; } = new(owner, "1.0", "schema-v1", 17,
            complete ? FullDatabaseContract.Format : "pg-custom-data-v1",
            complete ? FullDatabaseContract.Categories : ["members"], []);

        public Task WriteTo(Stream destination, CancellationToken token) => Task.CompletedTask;
    }

    private sealed class FakeKeys : IRecoveryKeys
    {
        public Guid Active { get; } = Guid.NewGuid();
        public byte[] Open(Guid id) => id == Active ? new byte[32] : throw new CryptographicException();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeStorage : IBackupStorage
    {
        public Destination Kind => Destination.Local;
        public Manifest? Existing { get; set; }
        public Func<Request, Manifest>? AfterPublish { get; set; }
        public Owner? OverrideVerifiedOwner { get; set; }
        public bool TamperAfterPublish { get; set; }
        public Manifest? Published { get; private set; }
        public int PublishCalls { get; private set; }
        public int VerifyCalls { get; private set; }

        public Task<Manifest> Publish(Request request, IBackupSource source, IRecoveryKeys keys,
            Action<Stage> progress, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            PublishCalls++;
            Published = AfterPublish?.Invoke(request) ?? ManifestFor(request.Id, request.Source, request.Purpose, request.Created);
            return Task.FromResult(Published);
        }

        public Task<Manifest> Verify(Guid id, Owner owner, IRecoveryKeys keys, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            VerifyCalls++;
            var result = Existing ?? Published;
            if (result is null) throw new FileNotFoundException();
            if (id != result.Request.Id || owner != result.Request.Source.Owner)
                throw new UnauthorizedAccessException();
            if (OverrideVerifiedOwner is { } overrideOwner)
                result = result with { Request = result.Request with { Source = result.Request.Source with { Owner = overrideOwner } } };
            if (TamperAfterPublish && VerifyCalls > 1)
                result = result with { Sha256 = new string('B', 64) };
            return Task.FromResult(result);
        }
    }
}
