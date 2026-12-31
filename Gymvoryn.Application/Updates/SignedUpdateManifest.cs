using System.Buffers;
using System.Security.Cryptography;
using System.Text;

namespace Gymvoryn.Application.Updates;

/// <summary>
/// Describes one immutable application package. The detached signature is RSA-PSS/SHA-256
/// over <see cref="GetSigningPayload"/>; package bytes are separately authenticated by length
/// and SHA-256. No signing private key belongs in this application.
/// </summary>
public sealed record SignedUpdateManifest(
    int SchemaVersion,
    string Product,
    string Version,
    string MinimumApplicationVersion,
    string? MaximumApplicationVersion,
    string Platform,
    long PackageLength,
    string PackageSha256,
    string KeyId,
    DateTimeOffset PublishedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string SignatureBase64);

public sealed record SignedUpdateValidationResult(bool Accepted, string Code)
{
    public static SignedUpdateValidationResult Success { get; } = new(true, "accepted");
    public static SignedUpdateValidationResult Reject(string code) => new(false, code);
}

/// <summary>
/// Validates release metadata and package integrity without downloading, installing or executing
/// anything. The caller supplies a deployment-controlled map of trusted key ids to DER Subject
/// Public Key Info bytes. This class contains no embedded trust anchor or private key.
/// </summary>
public static class SignedUpdateManifestValidator
{
    public const int CurrentSchemaVersion = 1;
    public const long MaximumPackageLength = 2L * 1024 * 1024 * 1024;
    private const int MinimumRsaBits = 3072;
    private const string ProductId = "Gymvoryn";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>
    /// Produces the versioned, deterministic byte sequence that release tooling must sign.
    /// All values are length-prefixed UTF-8 or fixed-width integers; signature text is excluded.
    /// </summary>
    public static byte[] GetSigningPayload(SignedUpdateManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        using var stream = new MemoryStream(512);
        using (var writer = new BinaryWriter(stream, StrictUtf8, leaveOpen: true))
        {
            writer.Write("Gymvoryn.ReleaseManifest");
            writer.Write(manifest.SchemaVersion);
            WriteText(writer, manifest.Product);
            WriteText(writer, manifest.Version);
            WriteText(writer, manifest.MinimumApplicationVersion);
            WriteText(writer, manifest.MaximumApplicationVersion ?? "");
            WriteText(writer, manifest.Platform);
            writer.Write(manifest.PackageLength);
            WriteText(writer, manifest.PackageSha256.ToUpperInvariant());
            WriteText(writer, manifest.KeyId);
            writer.Write(manifest.PublishedAtUtc.UtcTicks);
            writer.Write(manifest.ExpiresAtUtc.UtcTicks);
            writer.Flush();
        }
        return stream.ToArray();
    }

    public static async Task<SignedUpdateValidationResult> ValidateAsync(
        SignedUpdateManifest manifest,
        Stream package,
        string currentApplicationVersion,
        string expectedPlatform,
        DateTimeOffset nowUtc,
        IReadOnlyDictionary<string, byte[]> trustedPublicKeys,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(trustedPublicKeys);
        if (!package.CanRead) return SignedUpdateValidationResult.Reject("package_unreadable");

        if (manifest.SchemaVersion != CurrentSchemaVersion ||
            !StringComparer.Ordinal.Equals(manifest.Product, ProductId) ||
            string.IsNullOrWhiteSpace(manifest.KeyId) || manifest.KeyId.Length > 64 ||
            string.IsNullOrWhiteSpace(manifest.Platform) || manifest.Platform.Length > 80 ||
            !StringComparer.Ordinal.Equals(manifest.Platform, expectedPlatform) ||
            manifest.PackageLength is <= 0 or > MaximumPackageLength ||
            !IsSha256(manifest.PackageSha256) || manifest.SignatureBase64 is not { Length: > 0 and <= 8192 } ||
            manifest.PublishedAtUtc.Offset != TimeSpan.Zero || manifest.ExpiresAtUtc.Offset != TimeSpan.Zero ||
            manifest.ExpiresAtUtc <= manifest.PublishedAtUtc ||
            manifest.PublishedAtUtc > nowUtc.ToUniversalTime().AddMinutes(5) ||
            manifest.ExpiresAtUtc <= nowUtc.ToUniversalTime())
            return SignedUpdateValidationResult.Reject("manifest_invalid_or_expired");

        if (!TryVersion(manifest.Version, out var target) ||
            !TryVersion(manifest.MinimumApplicationVersion, out var minimum) ||
            !TryVersion(currentApplicationVersion, out var current) ||
            target <= current || current < minimum)
            return SignedUpdateValidationResult.Reject("version_incompatible");

        Version? maximum = null;
        if (manifest.MaximumApplicationVersion is { Length: > 0 } maximumText &&
            (!TryVersion(maximumText, out maximum) || current > maximum))
            return SignedUpdateValidationResult.Reject("version_incompatible");
        if (maximum is not null && minimum > maximum)
            return SignedUpdateValidationResult.Reject("version_range_invalid");

        if (!trustedPublicKeys.TryGetValue(manifest.KeyId, out var publicKey) || publicKey is not { Length: > 0 })
            return SignedUpdateValidationResult.Reject("signing_key_untrusted");

        byte[] signature;
        try { signature = Convert.FromBase64String(manifest.SignatureBase64); }
        catch (FormatException) { return SignedUpdateValidationResult.Reject("signature_invalid"); }

        try
        {
            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(publicKey, out var consumed);
            if (consumed != publicKey.Length || rsa.KeySize < MinimumRsaBits ||
                !rsa.VerifyData(GetSigningPayload(manifest), signature, HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pss))
                return SignedUpdateValidationResult.Reject("signature_invalid");
        }
        catch (CryptographicException)
        {
            return SignedUpdateValidationResult.Reject("signing_key_invalid");
        }
        catch (ArgumentException)
        {
            return SignedUpdateValidationResult.Reject("manifest_invalid_or_expired");
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        long total = 0;
        try
        {
            while (true)
            {
                var read = await package.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0) break;
                total = checked(total + read);
                if (total > manifest.PackageLength || total > MaximumPackageLength)
                    return SignedUpdateValidationResult.Reject("package_size_mismatch");
                hash.AppendData(buffer, 0, read);
            }
        }
        catch (OverflowException)
        {
            return SignedUpdateValidationResult.Reject("package_size_mismatch");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            ArrayPool<byte>.Shared.Return(buffer);
        }

        if (total != manifest.PackageLength) return SignedUpdateValidationResult.Reject("package_size_mismatch");
        var actualHash = Convert.ToHexString(hash.GetHashAndReset());
        return StringComparer.OrdinalIgnoreCase.Equals(actualHash, manifest.PackageSha256)
            ? SignedUpdateValidationResult.Success
            : SignedUpdateValidationResult.Reject("package_hash_mismatch");
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } &&
        value.All(Uri.IsHexDigit);

    private static bool TryVersion(string? value, out Version version)
    {
        version = new Version(0, 0);
        if (value is not { Length: > 0 and <= 32 } || !Version.TryParse(value, out var parsed) || parsed is null)
            return false;
        version = parsed;
        return true;
    }

    private static void WriteText(BinaryWriter writer, string value)
    {
        var bytes = StrictUtf8.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }
}
