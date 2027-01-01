using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Gymvoryn.Application.Updates;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>Versioned HTTPS feed response. The package is not trusted until the existing signed
/// manifest validator verifies its signature and bytes.</summary>
public sealed record UpdateFeedDocument(int SchemaVersion, Guid OfferId, SignedUpdateManifest Manifest, Uri PackageUri);

/// <summary>Strict, bounded feed reader. Default transport preserves system TLS validation and rejects redirects.</summary>
public sealed class HttpsUpdateDiscovery(HttpClient client, Uri feedUri) : IAuthenticatedUpdateDiscovery
{
    public const int MaximumFeedBytes = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static HttpClient CreateDefaultTransport(TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero || timeout == Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException(nameof(timeout));
        return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = timeout };
    }

    public async Task<AuthenticatedUpdateOffer?> DiscoverAsync(CancellationToken cancellationToken)
    {
        if (!IsSafeHttps(feedUri)) throw new InvalidOperationException("Update feed configuration is invalid.");
        using var request = new HttpRequestMessage(HttpMethod.Get, feedUri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (response.RequestMessage?.RequestUri is not { } finalUri || finalUri != feedUri)
            throw new InvalidDataException("Update feed redirect was rejected.");
        if (response.StatusCode == HttpStatusCode.NoContent) return null;
        if (response.StatusCode != HttpStatusCode.OK ||
            response.Content.Headers.ContentLength is > MaximumFeedBytes)
            throw new InvalidDataException("Update feed response was rejected.");

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            var read = await stream.ReadAsync(chunk.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            if (buffer.Length + read > MaximumFeedBytes)
                throw new InvalidDataException("Update feed response exceeds its limit.");
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
        var document = JsonSerializer.Deserialize<UpdateFeedDocument>(buffer.ToArray(), Json)
            ?? throw new InvalidDataException("Update feed response is empty.");
        if (document.SchemaVersion != 1 || document.OfferId == Guid.Empty || document.Manifest is null ||
            !IsSafeHttps(document.PackageUri) || !SameOrigin(feedUri, document.PackageUri))
            throw new InvalidDataException("Update feed contract or package origin is invalid.");
        return new AuthenticatedUpdateOffer(document.OfferId, document.Manifest, document.PackageUri,
            feedUri.GetLeftPart(UriPartial.Authority));
    }

    private static bool IsSafeHttps(Uri? uri) => uri is { IsAbsoluteUri: true } && uri.Scheme == Uri.UriSchemeHttps &&
        string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Fragment);

    private static bool SameOrigin(Uri left, Uri right) =>
        string.Equals(left.Scheme, right.Scheme, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(left.Host, right.Host, StringComparison.OrdinalIgnoreCase) && left.Port == right.Port;
}

public sealed record SignedUpdatePackageStagerOptions(string Directory, string CurrentVersion, string Platform,
    Uri TrustedPackageOrigin, IReadOnlyDictionary<string, byte[]> TrustedPublicKeys);

/// <summary>Bridges the lifecycle to SignedUpdateStager. It returns only content-addressed packages
/// that passed signature, version, platform, expiry, length and hash validation.</summary>
public sealed class SignedUpdatePackageStagerAdapter(
    SignedUpdateStager stager,
    TimeProvider clock,
    SignedUpdatePackageStagerOptions options) : IVerifiedUpdatePackageStager
{
    public async Task<VerifiedUpdatePackage> StageAndVerifyAsync(Guid operationId,
        AuthenticatedUpdateOffer offer, CancellationToken cancellationToken)
    {
        if (operationId == Guid.Empty || !ValidOptions(options) ||
            !SameOrigin(offer.PackageUri, options.TrustedPackageOrigin))
            throw new InvalidDataException("Update package staging configuration is invalid.");
        var result = await stager.StageAsync(offer.PackageUri, offer.Manifest, options.CurrentVersion,
            options.Platform, clock.GetUtcNow(), options.TrustedPublicKeys, options.Directory, cancellationToken)
            .ConfigureAwait(false);
        if (!result.Accepted || result.Package is null)
            throw new InvalidDataException("Signed update package was rejected.");
        return ToVerified(result.Package);
    }

    public async Task<VerifiedUpdatePackage?> RevalidateStagedAsync(UpdateLifecycleRecord record,
        CancellationToken cancellationToken)
    {
        if (!ValidOptions(options) || string.IsNullOrWhiteSpace(record.PackagePath) ||
            string.IsNullOrWhiteSpace(record.PackageSha256) || record.PackageLength is not > 0 ||
            !PathMatches(record.PackagePath, record.PackageSha256)) return null;
        try
        {
            await using var stream = new FileStream(record.PackagePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var result = await SignedUpdateManifestValidator.ValidateAsync(record.Manifest, stream,
                record.CurrentVersion, options.Platform, clock.GetUtcNow(), options.TrustedPublicKeys,
                cancellationToken).ConfigureAwait(false);
            if (!result.Accepted || stream.Length != record.PackageLength) return null;
            return new(record.TargetVersion, record.PackageSha256, record.PackageLength.Value, record.PackagePath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                      System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    private VerifiedUpdatePackage ToVerified(StagedUpdatePackage package)
    {
        if (!PathMatches(package.LocalPath, package.PackageSha256))
            throw new InvalidDataException("Signed update package path is outside its configured staging directory.");
        return new VerifiedUpdatePackage(package.Version, package.PackageSha256, package.PackageLength,
            package.LocalPath);
    }

    private bool PathMatches(string path, string hash)
    {
        if (!IsHash(hash) || !Path.IsPathFullyQualified(path)) return false;
        try
        {
            var root = Path.GetFullPath(options.Directory);
            var expected = Path.GetFullPath(Path.Combine(root, hash.ToLowerInvariant() + ".gvu"));
            var actual = Path.GetFullPath(path);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!string.Equals(actual, expected, comparison) || HasReparseAncestor(root)) return false;
            return File.Exists(actual) && (File.GetAttributes(actual) & FileAttributes.ReparsePoint) == 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static bool ValidOptions(SignedUpdatePackageStagerOptions value) =>
        !string.IsNullOrWhiteSpace(value.Directory) && Path.IsPathFullyQualified(value.Directory) &&
        !string.IsNullOrWhiteSpace(value.CurrentVersion) && !string.IsNullOrWhiteSpace(value.Platform) &&
        IsSafeHttps(value.TrustedPackageOrigin) && value.TrustedPublicKeys is { Count: > 0 } &&
        value.TrustedPublicKeys.All(pair =>
            !string.IsNullOrWhiteSpace(pair.Key) && pair.Value is { Length: > 0 and <= 4096 });

    private static bool HasReparseAncestor(string path)
    {
        var current = new DirectoryInfo(Path.GetFullPath(path));
        if (!current.Exists) return true;
        for (; current is not null; current = current.Parent)
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0) return true;
        return false;
    }

    private static bool IsHash(string value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static bool SameOrigin(Uri uri, Uri trustedOrigin) => uri.IsAbsoluteUri &&
        uri.Scheme == Uri.UriSchemeHttps && string.Equals(uri.Scheme, trustedOrigin.Scheme, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(uri.Host, trustedOrigin.Host, StringComparison.OrdinalIgnoreCase) && uri.Port == trustedOrigin.Port &&
        string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Fragment);

    private static bool IsSafeHttps(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps &&
        string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Fragment);
}
