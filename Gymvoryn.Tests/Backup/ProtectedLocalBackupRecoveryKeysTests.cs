using Gymvoryn.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;

namespace Gymvoryn.Tests.Backup;

public sealed class ProtectedLocalBackupRecoveryKeysTests
{
    [Fact]
    public void KeyRingSurvivesRestartAndRotationRetainsPreviousArtifactKeys()
    {
        using var directory = new TemporaryDirectory();
        var protector = new EphemeralDataProtectionProvider().CreateProtector("synthetic.backup-keyring.v1");
        var path = Path.Combine(directory.Path, "recovery.gvk");
        Guid first;
        byte[] original;
        using (var ring = ProtectedLocalBackupRecoveryKeys.InitializeOrOpen(path, protector))
        {
            first = ring.Active;
            original = ring.Open(first);
            var next = ring.Rotate();
            Assert.NotEqual(first, next);
            Assert.Equal(32, ring.Open(next).Length);
        }

        using var restarted = ProtectedLocalBackupRecoveryKeys.Open(path, protector);
        Assert.NotEqual(first, restarted.Active);
        Assert.Equal(original, restarted.Open(first));
        CryptographicOperations.ZeroMemory(original);
    }

    [Fact]
    public void MissingKeyRingIsInitializedOnceButExistingRingIsNeverSilentlyReplaced()
    {
        using var directory = new TemporaryDirectory();
        var protector = new EphemeralDataProtectionProvider().CreateProtector("synthetic.backup-keyring.v1");
        var path = Path.Combine(directory.Path, "recovery.gvk");
        Guid active;
        using (var ring = ProtectedLocalBackupRecoveryKeys.InitializeOrOpen(path, protector)) active = ring.Active;
        using var reopened = ProtectedLocalBackupRecoveryKeys.InitializeOrOpen(path, protector);
        Assert.Equal(active, reopened.Active);
    }

    [Fact]
    public void WrongProtectorAndTamperedCiphertextFailClosed()
    {
        using var directory = new TemporaryDirectory();
        var first = new EphemeralDataProtectionProvider().CreateProtector("synthetic.backup-keyring.v1");
        var wrong = new EphemeralDataProtectionProvider().CreateProtector("different.application.scope");
        var path = Path.Combine(directory.Path, "recovery.gvk");
        using (ProtectedLocalBackupRecoveryKeys.InitializeOrOpen(path, first)) { }
        Assert.Throws<CryptographicException>(() => ProtectedLocalBackupRecoveryKeys.Open(path, wrong));

        var bytes = File.ReadAllBytes(path);
        bytes[^1] ^= 0x40;
        File.WriteAllBytes(path, bytes);
        Assert.Throws<CryptographicException>(() => ProtectedLocalBackupRecoveryKeys.Open(path, first));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "gymvoryn-backup-keyring-test-" + Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, true); }
    }
}
