using Gymvoryn.Backup;
using Gymvoryn.Infrastructure.Identity;
using System.Security.Cryptography;
using BackupSnapshot = Gymvoryn.Backup.Snapshot;

namespace Gymvoryn.Tests.Installer;

public sealed class AuthorizedLocalMigrationWorkflowTests
{
    private static readonly Owner Installation = new(Boundary.Installation, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private const string MigrationConnection = "Host=localhost;Database=gymvoryn_local;Username=gym_local_setup;Password=synthetic";

    [Fact]
    public async Task FreshEmptyDatabaseMigratesWithoutCreatingADataBackup()
    {
        var migrationCalls = 0;

        var result = await AuthorizedLocalMigrationRunner.RunForInstallationAsync(MigrationConnection,
            true, true, new FixedInspector(new(false, false, false, false, false, false, false)), null,
            fullBackupSource: null, storage: null, recoveryKeys: null,
            migrate: (_, _) => { migrationCalls++; return Task.CompletedTask; });

        Assert.Null(result);
        Assert.Equal(1, migrationCalls);
    }

    [Fact]
    public async Task ExistingDatabasePublishesAndReverifiesCompleteEncryptedBackupBeforeMigration()
    {
        var storage = new FakeStorage();
        var source = new FakeSource(Installation, complete: true);
        var migrationCalls = 0;

        var manifest = await AuthorizedLocalMigrationRunner.RunForInstallationAsync(MigrationConnection,
            true, true, new FixedInspector(new(true, false, false, false, false, false, true)), Installation,
            () => source, storage, new FakeKeys(), (_, _) => { migrationCalls++; return Task.CompletedTask; });

        Assert.NotNull(manifest);
        Assert.Equal(Purpose.PreUpgrade, manifest!.Request.Purpose);
        Assert.Equal("Encrypted", manifest.Status);
        Assert.Equal(1, storage.PublishCalls);
        Assert.Equal(1, storage.VerifyCalls);
        Assert.Equal(1, migrationCalls);
    }

    [Fact]
    public async Task ExistingDatabaseRefusesIncompleteBackupAndDoesNotMigrate()
    {
        var storage = new FakeStorage();
        var migrationCalls = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AuthorizedLocalMigrationRunner.RunForInstallationAsync(MigrationConnection, true, true,
                new FixedInspector(new(true, false, false, false, false, false, false)), Installation,
                () => new FakeSource(Installation, complete: false), storage, new FakeKeys(),
                (_, _) => { migrationCalls++; return Task.CompletedTask; }));

        Assert.Equal(0, storage.PublishCalls);
        Assert.Equal(0, migrationCalls);
    }

    [Fact]
    public async Task ExistingDatabaseWithoutBoundInstallationCannotUseFreshPath()
    {
        var migrationCalls = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AuthorizedLocalMigrationRunner.RunForInstallationAsync(MigrationConnection, true, true,
                new FixedInspector(new(true, false, false, false, false, false, true)), owner: null,
                fullBackupSource: null, storage: null, recoveryKeys: null,
                migrate: (_, _) => { migrationCalls++; return Task.CompletedTask; }));

        Assert.Equal(0, migrationCalls);
    }

    [Fact]
    public async Task FailedInventoryNeverFallsBackToFreshDatabasePath()
    {
        var storage = new FakeStorage();
        var migrationCalls = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AuthorizedLocalMigrationRunner.RunForInstallationAsync(MigrationConnection, true, true,
                new FailedInspector(), Installation, () => new FakeSource(Installation, complete: true),
                storage, new FakeKeys(), (_, _) => { migrationCalls++; return Task.CompletedTask; }));

        Assert.Equal(0, storage.PublishCalls);
        Assert.Equal(0, migrationCalls);
    }

    private sealed class FixedInspector(LocalDatabaseInventory inventory) : ILocalDatabaseInspector
    {
        public Task<LocalDatabaseInventory> InspectAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(inventory);
        }
    }

    private sealed class FailedInspector : ILocalDatabaseInspector
    {
        public Task<LocalDatabaseInventory> InspectAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<LocalDatabaseInventory>(new InvalidOperationException("inventory unavailable"));
    }

    private sealed class FakeSource(Owner owner, bool complete) : IBackupSource
    {
        public BackupSnapshot Description { get; } = new(owner, "1.0", "schema-v1", 17,
            complete ? FullDatabaseContract.Format : "branch-jsonl-v1",
            complete ? FullDatabaseContract.Categories : ["members"], []);
        public Task WriteTo(Stream destination, CancellationToken token) => Task.CompletedTask;
    }

    private sealed class FakeKeys : IRecoveryKeys
    {
        public Guid Active { get; } = Guid.NewGuid();
        public byte[] Open(Guid id) => id == Active ? new byte[32] : throw new CryptographicException();
    }

    private sealed class FakeStorage : IBackupStorage
    {
        private Manifest? _manifest;
        public Destination Kind => Destination.Local;
        public int PublishCalls { get; private set; }
        public int VerifyCalls { get; private set; }

        public Task<Manifest> Publish(Request request, IBackupSource source, IRecoveryKeys keys,
            Action<Stage> progress, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Assert.Equal(request.Source, source.Description);
            PublishCalls++;
            _manifest = new Manifest(1, request, request.Created, keys.Active,
                "AES-256-GCM/HKDF-SHA256", 128, 256, new string('A', 64), "Encrypted");
            return Task.FromResult(_manifest);
        }

        public Task<Manifest> Verify(Guid id, Owner owner, IRecoveryKeys keys, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            VerifyCalls++;
            if (_manifest is null || _manifest.Request.Id != id || _manifest.Request.Source.Owner != owner)
                throw new UnauthorizedAccessException();
            return Task.FromResult(_manifest);
        }
    }
}
