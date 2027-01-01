using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Backup;
using Microsoft.AspNetCore.DataProtection;
using System.Text;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using BackupSnapshot = Gymvoryn.Backup.Snapshot;

namespace Gymvoryn.Tests.Installer;

public sealed class ProtectedLocalDeploymentConfigurationTests
{
    private static readonly LocalDeploymentConfiguration Valid = new(1,
        "Host=localhost;Database=gymvoryn_local;Username=gym_local;Password=runtime-synthetic;Include Error Detail=false",
        "Host=localhost;Database=gymvoryn_local;Username=gym_local_setup;Password=migration-synthetic;Include Error Detail=false",
        new string('A', 64), new string('B', 64), "https://api.example.test/");

    [Fact]
    public void ProtectedPayloadRoundTripsWithoutPlaintextFileContents()
    {
        using var directory = new TemporaryDirectory();
        var protector = new EphemeralDataProtectionProvider().CreateProtector("synthetic.local-config.test");
        var path = Path.Combine(directory.Path, "deployment.gvc");
        ProtectedLocalDeploymentConfigurationProvider.SaveProtectedAtomically(path, Valid, protector);

        Assert.Equal(Valid, ProtectedLocalDeploymentConfigurationProvider.Load(path, protector));
        var disk = File.ReadAllBytes(path);
        var text = Encoding.UTF8.GetString(disk);
        Assert.DoesNotContain("runtime-synthetic", text, StringComparison.Ordinal);
        Assert.DoesNotContain("migration-synthetic", text, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(directory.Path, ".gymvoryn-config-*.tmp"));
    }

    [Fact]
    public void AtomicConfigurationReplacementPreservesLastGoodOnInvalidInput()
    {
        using var directory = new TemporaryDirectory();
        var protector = new EphemeralDataProtectionProvider().CreateProtector("synthetic.local-config.test");
        var path = Path.Combine(directory.Path, "deployment.gvc");
        ProtectedLocalDeploymentConfigurationProvider.SaveProtectedAtomically(path, Valid, protector);
        var previous = File.ReadAllBytes(path);

        Assert.Throws<CryptographicException>(() => ProtectedLocalDeploymentConfigurationProvider.SaveProtectedAtomically(
            path, Valid with { LocalDatabase = Valid.LocalSetup }, protector));

        Assert.Equal(previous, File.ReadAllBytes(path));
        Assert.Equal(Valid, ProtectedLocalDeploymentConfigurationProvider.Load(path, protector));
    }

    [Fact]
    public void TlsCertificateMustHaveLocalhostAndLoopbackSanAndServerAuthUsage()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        san.AddIpAddress(System.Net.IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new("1.3.6.1.5.5.7.3.1") }, critical: true));
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));

        var error = Assert.Throws<InvalidOperationException>(() =>
            ProtectedLocalDeploymentConfigurationProvider.ValidateTlsServerCertificate(certificate));
        Assert.Contains("chain", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TlsCertificateRequiresServerAuthAndBothLoopbackNames()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new("1.3.6.1.5.5.7.3.1") }, critical: true));
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));

        Assert.Throws<InvalidOperationException>(() =>
            ProtectedLocalDeploymentConfigurationProvider.ValidateTlsServerCertificate(certificate));
    }

    [Fact]
    public void RejectsTamperingAndMissingFile()
    {
        using var directory = new TemporaryDirectory();
        var protector = new EphemeralDataProtectionProvider().CreateProtector("synthetic.local-config.test");
        var path = Path.Combine(directory.Path, "deployment.gvc");
        Assert.Throws<InvalidOperationException>(() => ProtectedLocalDeploymentConfigurationProvider.Load(path, protector));
        File.WriteAllBytes(path, [1, 2, 3, 4]);
        Assert.Throws<InvalidOperationException>(() => ProtectedLocalDeploymentConfigurationProvider.Load(path, protector));
    }

    [Fact]
    public void RejectsRuntimeUseOfMigrationRoleAndInvalidTlsReference()
    {
        var protector = new EphemeralDataProtectionProvider().CreateProtector("synthetic.local-config.test");
        Assert.Throws<System.Security.Cryptography.CryptographicException>(() =>
            ProtectedLocalDeploymentConfigurationProvider.Protect(Valid with { LocalDatabase = Valid.LocalSetup }, protector));
        Assert.Throws<System.Security.Cryptography.CryptographicException>(() =>
            ProtectedLocalDeploymentConfigurationProvider.Protect(Valid with { TlsCertificateSha256 = "bad" }, protector));
        Assert.Throws<System.Security.Cryptography.CryptographicException>(() =>
            ProtectedLocalDeploymentConfigurationProvider.Protect(Valid with { ActivationCloudOrigin = "http://api.example.test/" }, protector));
        Assert.Throws<System.Security.Cryptography.CryptographicException>(() =>
            ProtectedLocalDeploymentConfigurationProvider.Protect(Valid with { ActivationOperatorCode = "short" }, protector));
    }

    [Fact]
    public void BackupCredentialIsProtectedAndRequiresPinnedLocalToolsAndStorage()
    {
        using var directory = new TemporaryDirectory();
        var backupDirectory = Directory.CreateDirectory(System.IO.Path.Combine(directory.Path, "backups")).FullName;
        var toolsDirectory = Directory.CreateDirectory(System.IO.Path.Combine(directory.Path, "tools")).FullName;
        var configured = Valid with
        {
            BackupDatabase = "Host=127.0.0.1;Port=5432;Database=gymvoryn_local;Username=gym_backup_reader;Password=backup-secret;SSL Mode=VerifyFull",
            BackupDirectory = backupDirectory,
            PostgresToolsDirectory = toolsDirectory,
            RecoveryStageDatabase = "Host=127.0.0.1;Port=5432;Database=gym_stage_0123456789abcdef0123456789abcdef;Username=gym_recovery_stage;Password=recovery-secret;SSL Mode=VerifyFull",
            PostgresToolSha256 = new Dictionary<string, string>
            {
                ["pg_dump"] = new string('A', 64),
                ["pg_restore"] = new string('B', 64),
                ["psql"] = new string('C', 64)
            }
        };
        var protector = new EphemeralDataProtectionProvider().CreateProtector("synthetic.local-config.test");
        var protectedFile = System.IO.Path.Combine(directory.Path, "deployment.gvc");

        ProtectedLocalDeploymentConfigurationProvider.SaveProtectedAtomically(protectedFile, configured, protector);

        var ciphertext = File.ReadAllText(protectedFile);
        Assert.DoesNotContain("backup-secret", ciphertext, StringComparison.Ordinal);
        Assert.DoesNotContain("recovery-secret", ciphertext, StringComparison.Ordinal);
        var recovered = ProtectedLocalDeploymentConfigurationProvider.Load(protectedFile, protector);
        Assert.Equal(configured.BackupDatabase, recovered.BackupDatabase);
        Assert.Equal(configured.RecoveryStageDatabase, recovered.RecoveryStageDatabase);
        Assert.Equal(configured.PostgresToolSha256, recovered.PostgresToolSha256);
        Assert.Throws<CryptographicException>(() => ProtectedLocalDeploymentConfigurationProvider.Protect(
            configured with { BackupDatabase = configured.BackupDatabase.Replace("gym_backup_reader", "gym_local", StringComparison.Ordinal) }, protector));
        Assert.Throws<CryptographicException>(() => ProtectedLocalDeploymentConfigurationProvider.Protect(
            configured with { PostgresToolSha256 = new Dictionary<string, string> { ["pg_dump"] = new string('A', 64) } }, protector));
        Assert.Throws<CryptographicException>(() => ProtectedLocalDeploymentConfigurationProvider.Protect(
            configured with { BackupDatabase = configured.BackupDatabase.Replace("127.0.0.1", "backup.example.test", StringComparison.Ordinal) }, protector));
        Assert.Throws<CryptographicException>(() => ProtectedLocalDeploymentConfigurationProvider.Protect(
            configured with { BackupDatabase = configured.BackupDatabase.Replace("gymvoryn_local", "another_database", StringComparison.Ordinal) }, protector));
        Assert.Throws<CryptographicException>(() => ProtectedLocalDeploymentConfigurationProvider.Protect(
            configured with { RecoveryStageDatabase = configured.RecoveryStageDatabase.Replace("gym_recovery_stage", "gym_local", StringComparison.Ordinal) }, protector));
        Assert.Throws<CryptographicException>(() => ProtectedLocalDeploymentConfigurationProvider.Protect(
            configured with { RecoveryStageDatabase = configured.RecoveryStageDatabase.Replace("127.0.0.1", "stage.example.test", StringComparison.Ordinal) }, protector));
        Assert.Throws<CryptographicException>(() => ProtectedLocalDeploymentConfigurationProvider.Protect(
            configured with { RecoveryStageDatabase = configured.RecoveryStageDatabase.Replace("gym_stage_0123456789abcdef0123456789abcdef", "gymvoryn_local", StringComparison.Ordinal) }, protector));
    }

    [Fact]
    public async Task BackupRlsProvisionerRejectsDatabaseMismatchBeforeOpeningConnections()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => LocalBackupRlsAccessProvisioner.EnsureFullReadCoverageAsync(
            "Host=localhost;Port=5432;Database=gymvoryn_local;Username=gym_local_setup;Password=setup-synthetic",
            "Host=localhost;Port=5432;Database=gym_other;Username=gym_backup_reader;Password=backup-synthetic;SSL Mode=VerifyFull"));
    }

    [Fact]
    public async Task BackupRlsProvisionerRejectsUnverifiedTlsAndUnsafeSetupRoleBeforeConnecting()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => LocalBackupRlsAccessProvisioner.EnsureFullReadCoverageAsync(
            "Host=localhost;Database=gymvoryn_local;Username=gym_migrator;Password=setup-synthetic",
            "Host=localhost;Database=gymvoryn_local;Username=gym_backup_reader;Password=backup-synthetic;SSL Mode=VerifyFull"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => LocalBackupRlsAccessProvisioner.EnsureFullReadCoverageAsync(
            "Host=localhost;Database=gymvoryn_local;Username=gym_local_setup;Password=setup-synthetic",
            "Host=localhost;Database=gymvoryn_local;Username=gym_backup_reader;Password=backup-synthetic;SSL Mode=Prefer"));
    }

    [Fact]
    public async Task RecoveryStageCapacityRejectsUnrestrictedOrUnverifiedConnectionsBeforeConnecting()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => LocalInstallationRestoreStage.MeasureAvailableBytesAsync(
            "Host=stage.example.test;Port=5432;Database=gym_stage_0123456789abcdef0123456789abcdef;Username=gym_recovery_stage;Password=synthetic;SSL Mode=VerifyFull"));
        await Assert.ThrowsAsync<InvalidDataException>(() => LocalInstallationRestoreStage.MeasureAvailableBytesAsync(
            "Host=127.0.0.1;Port=5432;Database=gym_stage_0123456789abcdef0123456789abcdef;Username=gym_local;Password=synthetic;SSL Mode=Prefer"));
    }

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void TemporaryBackupPassfileIsRestrictedToExistingServiceProfileAndDeletedOnDispose()
    {
        using var directory = new TemporaryDirectory();
        var backupDirectory = Directory.CreateDirectory(System.IO.Path.Combine(directory.Path, "backups")).FullName;
        var toolsDirectory = Directory.CreateDirectory(System.IO.Path.Combine(directory.Path, "tools")).FullName;
        var configured = Valid with
        {
            BackupDatabase = "Host=127.0.0.1;Port=5432;Database=gymvoryn_local;Username=gym_backup_reader;Password=back\\:up-secret;SSL Mode=VerifyFull",
            BackupDirectory = backupDirectory,
            PostgresToolsDirectory = toolsDirectory,
            PostgresToolSha256 = new Dictionary<string, string>
            {
                ["pg_dump"] = new string('A', 64), ["pg_restore"] = new string('B', 64), ["psql"] = new string('C', 64)
            }
        };

        var passFile = ProtectedLocalDeploymentConfigurationProvider.CreateTemporaryBackupPassFile(configured, directory.Path);
        var path = passFile.Path;
        Assert.Contains("127.0.0.1:5432:gymvoryn_local:gym_backup_reader:back\\\\\\:up-secret", File.ReadAllText(path), StringComparison.Ordinal);
        passFile.Dispose();
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void InstalledHttpsProfileBindsOnlyTheBoundedLoopbackPortByContract()
    {
        Assert.Equal(55443, ProtectedLocalDeploymentConfigurationProvider.ValidateInstalledEndpointProfile(false, null, null));
        Assert.Equal(60000, ProtectedLocalDeploymentConfigurationProvider.ValidateInstalledEndpointProfile(false, null, "60000"));
        Assert.Throws<InvalidOperationException>(() => ProtectedLocalDeploymentConfigurationProvider.ValidateInstalledEndpointProfile(true, null, null));
        Assert.Throws<InvalidOperationException>(() => ProtectedLocalDeploymentConfigurationProvider.ValidateInstalledEndpointProfile(false, "http://0.0.0.0:5000", null));
        Assert.Throws<InvalidOperationException>(() => ProtectedLocalDeploymentConfigurationProvider.ValidateInstalledEndpointProfile(false, null, "80"));
        Assert.Throws<InvalidOperationException>(() => ProtectedLocalDeploymentConfigurationProvider.ValidateInstalledEndpointProfile(false, null, "not-a-port"));
    }

    [Fact]
    public async Task MigrationRunnerRequiresBothConfirmationsAndNeverAcceptsRuntimeCredential()
    {
        var calls = 0;
        Task Migrate(string _, CancellationToken __) { calls++; return Task.CompletedTask; }
        await Assert.ThrowsAsync<InvalidOperationException>(() => AuthorizedLocalMigrationRunner.RunAsync(
            Valid.LocalSetup, ownerAuthorized: false, explicitConfirmation: true, Migrate));
        await Assert.ThrowsAsync<InvalidOperationException>(() => AuthorizedLocalMigrationRunner.RunAsync(
            Valid.LocalSetup, ownerAuthorized: true, explicitConfirmation: false, Migrate));
        await Assert.ThrowsAsync<InvalidOperationException>(() => AuthorizedLocalMigrationRunner.RunAsync(
            Valid.LocalDatabase, ownerAuthorized: true, explicitConfirmation: true, Migrate));
        Assert.Equal(0, calls);
        await AuthorizedLocalMigrationRunner.RunAsync(Valid.LocalSetup, ownerAuthorized: true,
            explicitConfirmation: true, Migrate);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task MigrationRequiresFreshVerifiedCompleteInstallationBackup()
    {
        var now = DateTimeOffset.Parse("2027-01-01T12:00:00Z");
        var owner = new Owner(Boundary.Installation, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var source = new BackupSnapshot(owner, "1", "schema", 17, AuthorizedLocalMigrationRunner.FullDatabaseBackupFormat,
            ["tenant_configuration", "branches", "members", "membership_packages", "membership_history",
                "financial_accounts", "invoices_payments_refunds_ledger", "cash_registers", "attendance",
                "device_registrations_mappings", "access_policies_schedules_permissions",
                "sync_outbox_inbox_checkpoints", "application_settings", "audit_history", "supported_media"], []);
        var request = new Request(Guid.NewGuid(), Purpose.PreUpgrade, source, now.AddMinutes(-10));
        var manifest = new Manifest(1, request, now.AddMinutes(-5), Guid.NewGuid(), "AES-256-GCM/HKDF-SHA256",
            4096, 5120, new string('A', 64), "Encrypted");
        var storage = new VerificationStorage(manifest);
        var migrated = false;
        Task Migrate(string _, CancellationToken __) { migrated = true; return Task.CompletedTask; }

        await AuthorizedLocalMigrationRunner.RunWithVerifiedBackupAsync(Valid.LocalSetup, true, true,
            storage, request.Id, owner, new VerificationKeys(), Migrate,
            new FixedTimeProvider(now));

        Assert.True(migrated);
        Assert.Equal(1, storage.VerifyCalls);
    }

    [Fact]
    public async Task MigrationRejectsLimitedBranchExportEvenWhenItsIntegrityVerifies()
    {
        var now = DateTimeOffset.Parse("2027-01-01T12:00:00Z");
        var owner = new Owner(Boundary.Installation, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var limited = new BackupSnapshot(owner, "1", "schema", 17, "branch-jsonl-v1",
            ["branch_configuration", "members", "member_events", "membership_events", "member_finance"], []);
        var request = new Request(Guid.NewGuid(), Purpose.PreUpgrade, limited, now.AddMinutes(-10));
        var manifest = new Manifest(1, request, now.AddMinutes(-5), Guid.NewGuid(), "AES-256-GCM/HKDF-SHA256",
            4096, 5120, new string('A', 64), "Encrypted");
        var storage = new VerificationStorage(manifest);
        var migrated = false;
        Task Migrate(string _, CancellationToken __) { migrated = true; return Task.CompletedTask; }

        await Assert.ThrowsAsync<InvalidOperationException>(() => AuthorizedLocalMigrationRunner.RunWithVerifiedBackupAsync(
            Valid.LocalSetup, true, true, storage, request.Id, owner, new VerificationKeys(), Migrate,
            new FixedTimeProvider(now)));

        Assert.False(migrated);
        Assert.Equal(1, storage.VerifyCalls);
    }

    [Fact]
    public void FullBackupCoverageRequiresInstallationScopeAndEveryRequiredCategory()
    {
        var installation = new Owner(Boundary.Installation, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var categories = new[] { "tenant_configuration", "branches", "members", "membership_packages", "membership_history",
            "financial_accounts", "invoices_payments_refunds_ledger", "cash_registers", "attendance",
            "device_registrations_mappings", "access_policies_schedules_permissions",
            "sync_outbox_inbox_checkpoints", "application_settings", "audit_history", "supported_media" };
        Assert.True(AuthorizedLocalMigrationRunner.CoversCompleteLocalDatabase(new BackupSnapshot(installation, "1", "schema", 17,
            AuthorizedLocalMigrationRunner.FullDatabaseBackupFormat, categories, [])));
        Assert.False(AuthorizedLocalMigrationRunner.CoversCompleteLocalDatabase(new BackupSnapshot(installation, "1", "schema", 17,
            AuthorizedLocalMigrationRunner.FullDatabaseBackupFormat, categories[..^1], [])));
        Assert.False(AuthorizedLocalMigrationRunner.CoversCompleteLocalDatabase(new BackupSnapshot(
            new Owner(Boundary.Branch, installation.Tenant, installation.Branch, Guid.Empty), "1", "schema", 17,
            AuthorizedLocalMigrationRunner.FullDatabaseBackupFormat, categories, [])));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class VerificationKeys : IRecoveryKeys
    {
        public Guid Active { get; } = Guid.NewGuid();
        public byte[] Open(Guid id) => id == Active ? new byte[32] : throw new InvalidOperationException();
    }

    private sealed class VerificationStorage(Manifest manifest) : IBackupStorage
    {
        public Destination Kind => Destination.Local;
        public int VerifyCalls { get; private set; }
        public Task<Manifest> Verify(Guid id, Owner owner, IRecoveryKeys keys, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            VerifyCalls++;
            if (id != manifest.Request.Id || owner != manifest.Request.Source.Owner)
                throw new UnauthorizedAccessException();
            return Task.FromResult(manifest);
        }
        public Task<Manifest> Publish(Request request, IBackupSource source, IRecoveryKeys keys,
            Action<Stage> progress, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gymvoryn-config-test-" + Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, true); }
    }
}
