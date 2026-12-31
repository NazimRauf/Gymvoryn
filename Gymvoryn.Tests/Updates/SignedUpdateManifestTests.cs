using System.Security.Cryptography;
using Gymvoryn.Application.Updates;

namespace Gymvoryn.Tests.Updates;

public sealed class SignedUpdateManifestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AcceptsTrustedSignedCompatiblePackageWithMatchingIntegrity()
    {
        using var signer = RSA.Create(3072);
        var package = new byte[] { 1, 3, 3, 7, 5, 9 };
        var manifest = Signed(signer, package);
        var trusted = Trust(signer, manifest.KeyId);

        var result = await SignedUpdateManifestValidator.ValidateAsync(manifest, new MemoryStream(package),
            "1.2.0", "windows-x64", Now, trusted);

        Assert.True(result.Accepted);
        Assert.Equal("accepted", result.Code);
    }

    [Fact]
    public async Task RejectsUnsignedUntrustedAndTamperedManifest()
    {
        using var signer = RSA.Create(3072);
        var package = new byte[] { 2, 4, 6 };
        var signed = Signed(signer, package);
        var trusted = Trust(signer, signed.KeyId);

        var unsigned = await SignedUpdateManifestValidator.ValidateAsync(signed with { SignatureBase64 = "" },
            new MemoryStream(package), "1.2.0", "windows-x64", Now, trusted);
        var untrusted = await SignedUpdateManifestValidator.ValidateAsync(signed with { KeyId = "untrusted" },
            new MemoryStream(package), "1.2.0", "windows-x64", Now, trusted);
        var tampered = await SignedUpdateManifestValidator.ValidateAsync(signed with { Version = "1.9.0" },
            new MemoryStream(package), "1.2.0", "windows-x64", Now, trusted);

        Assert.Equal("manifest_invalid_or_expired", unsigned.Code);
        Assert.Equal("signing_key_untrusted", untrusted.Code);
        Assert.Equal("signature_invalid", tampered.Code);
    }

    [Fact]
    public async Task RejectsIncompatibleVersionPlatformAndExpiredManifest()
    {
        using var signer = RSA.Create(3072);
        var package = new byte[] { 8, 9, 10 };
        var manifest = Signed(signer, package);
        var trusted = Trust(signer, manifest.KeyId);

        var oldClient = await SignedUpdateManifestValidator.ValidateAsync(manifest, new MemoryStream(package),
            "1.1.0", "windows-x64", Now, trusted);
        var wrongPlatform = await SignedUpdateManifestValidator.ValidateAsync(manifest, new MemoryStream(package),
            "1.2.0", "linux-x64", Now, trusted);
        var expired = await SignedUpdateManifestValidator.ValidateAsync(manifest with
        {
            ExpiresAtUtc = Now.AddMinutes(-1),
            SignatureBase64 = "not-used-because-expired"
        }, new MemoryStream(package), "1.2.0", "windows-x64", Now, trusted);

        Assert.Equal("version_incompatible", oldClient.Code);
        Assert.Equal("manifest_invalid_or_expired", wrongPlatform.Code);
        Assert.Equal("manifest_invalid_or_expired", expired.Code);
    }

    [Fact]
    public async Task RejectsPackageLengthAndDigestMismatch()
    {
        using var signer = RSA.Create(3072);
        var package = new byte[] { 11, 12, 13, 14 };
        var manifest = Signed(signer, package);
        var trusted = Trust(signer, manifest.KeyId);

        var shortPackage = await SignedUpdateManifestValidator.ValidateAsync(manifest, new MemoryStream(package[..3]),
            "1.2.0", "windows-x64", Now, trusted);
        var wrongDigestBase = manifest with { PackageSha256 = Convert.ToHexString(SHA256.HashData([99, 98, 97])) };
        var wrongDigestManifest = Sign(signer, wrongDigestBase);
        var wrongDigest = await SignedUpdateManifestValidator.ValidateAsync(wrongDigestManifest,
            new MemoryStream(package), "1.2.0", "windows-x64", Now, trusted);

        Assert.Equal("package_size_mismatch", shortPackage.Code);
        Assert.Equal("package_hash_mismatch", wrongDigest.Code);
    }

    [Fact]
    public async Task HonorsCancellationWhileReadingPackage()
    {
        using var signer = RSA.Create(3072);
        var package = new byte[] { 4, 2 };
        var manifest = Signed(signer, package);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SignedUpdateManifestValidator.ValidateAsync(
            manifest, new MemoryStream(package), "1.2.0", "windows-x64", Now, Trust(signer, manifest.KeyId),
            cancellation.Token));
    }

    private static SignedUpdateManifest Signed(RSA signer, byte[] package)
    {
        var manifest = new SignedUpdateManifest(1, "Gymvoryn", "1.3.0", "1.2.0", "1.9.0",
            "windows-x64", package.Length, Convert.ToHexString(SHA256.HashData(package)), "release-2026",
            Now.AddMinutes(-1), Now.AddDays(7), "pending");
        return Sign(signer, manifest);
    }

    private static SignedUpdateManifest Sign(RSA signer, SignedUpdateManifest manifest) => manifest with
    {
        SignatureBase64 = Convert.ToBase64String(signer.SignData(
            SignedUpdateManifestValidator.GetSigningPayload(manifest), HashAlgorithmName.SHA256,
            RSASignaturePadding.Pss))
    };

    private static IReadOnlyDictionary<string, byte[]> Trust(RSA signer, string keyId) =>
        new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [keyId] = signer.ExportSubjectPublicKeyInfo()
        };
}
