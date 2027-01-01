using Gymvoryn.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using System.Text;

namespace Gymvoryn.Tests.Installer;

public sealed class ProtectedLocalDeploymentConfigurationTests
{
    private static readonly LocalDeploymentConfiguration Valid = new(1,
        "Host=localhost;Database=gymvoryn_local;Username=gym_local;Password=runtime-synthetic;Include Error Detail=false",
        "Host=localhost;Database=gymvoryn_local;Username=gym_local_setup;Password=migration-synthetic;Include Error Detail=false",
        new string('A', 64));

    [Fact]
    public void ProtectedPayloadRoundTripsWithoutPlaintextFileContents()
    {
        using var directory = new TemporaryDirectory();
        var protector = new EphemeralDataProtectionProvider().CreateProtector("synthetic.local-config.test");
        var path = Path.Combine(directory.Path, "deployment.gvc");
        var protectedBytes = ProtectedLocalDeploymentConfigurationProvider.Protect(Valid, protector);
        File.WriteAllBytes(path, protectedBytes);

        Assert.Equal(Valid, ProtectedLocalDeploymentConfigurationProvider.Load(path, protector));
        var disk = File.ReadAllBytes(path);
        var text = Encoding.UTF8.GetString(disk);
        Assert.DoesNotContain("runtime-synthetic", text, StringComparison.Ordinal);
        Assert.DoesNotContain("migration-synthetic", text, StringComparison.Ordinal);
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

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gymvoryn-config-test-" + Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, true); }
    }
}
