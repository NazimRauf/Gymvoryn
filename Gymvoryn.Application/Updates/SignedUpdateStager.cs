using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Gymvoryn.Application.Updates;

public sealed record StagedUpdatePackage(string PackageSha256, long PackageLength, string Version, string LocalPath);

public sealed record UpdateStagingResult(bool Accepted, string Code, StagedUpdatePackage? Package = null)
{
    public static UpdateStagingResult Reject(string code) => new(false, code);
}

/// <summary>
/// Downloads an update package over HTTPS into a pre-provisioned, protected staging directory,
/// validates the signed manifest and package bytes, then atomically publishes the verified file.
/// This service never installs, executes, replaces the running application, or performs rollback.
/// The host must use the platform's normal TLS certificate validation and disable redirects.
/// </summary>
public sealed class SignedUpdateStager(HttpClient client)
{
    /// <summary>
    /// Creates the default transport with automatic redirects disabled and the platform's
    /// normal certificate validation intact. Deployments may inject another transport only
    /// after qualifying equivalent TLS and redirect behavior.
    /// </summary>
    public static HttpClient CreateDefaultTransport(TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero || timeout == Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException(nameof(timeout));
        return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = timeout };
    }

    public async Task<UpdateStagingResult> StageAsync(
        Uri packageUri,
        SignedUpdateManifest manifest,
        string currentApplicationVersion,
        string expectedPlatform,
        DateTimeOffset nowUtc,
        IReadOnlyDictionary<string, byte[]> trustedPublicKeys,
        string protectedStagingDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(packageUri);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(trustedPublicKeys);

        if (!packageUri.IsAbsoluteUri || packageUri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(packageUri.UserInfo) || !string.IsNullOrEmpty(packageUri.Fragment))
            return UpdateStagingResult.Reject("update_uri_invalid");
        if (manifest.PackageLength is <= 0 or > SignedUpdateManifestValidator.MaximumPackageLength ||
            manifest.PackageSha256 is not { Length: 64 } || !manifest.PackageSha256.All(Uri.IsHexDigit))
            return UpdateStagingResult.Reject("manifest_invalid_or_expired");
        if (!IsProtectedStagingDirectory(protectedStagingDirectory, out var directory))
            return UpdateStagingResult.Reject("staging_directory_unavailable");

        var targetPath = Path.Combine(directory, manifest.PackageSha256.ToLowerInvariant() + ".gvu");
        var pendingPath = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".pending");
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, packageUri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            // Detect a handler that followed a redirect. Callers should also configure the handler
            // with AllowAutoRedirect=false so credentials and package bytes never cross origins.
            if (response.RequestMessage?.RequestUri is not { } finalUri ||
                !StringComparer.Ordinal.Equals(packageUri.AbsoluteUri, finalUri.AbsoluteUri))
                return UpdateStagingResult.Reject("redirect_rejected");
            if (response.StatusCode != HttpStatusCode.OK)
                return UpdateStagingResult.Reject("download_http_status_rejected");
            if (response.Content.Headers.ContentLength is { } contentLength && contentLength != manifest.PackageLength)
                return UpdateStagingResult.Reject("package_size_mismatch");

            await using (var output = new FileStream(pendingPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                64 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough))
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            {
                var buffer = new byte[64 * 1024];
                long total = 0;
                while (true)
                {
                    var read = await input.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                    if (read == 0) break;
                    total = checked(total + read);
                    if (total > manifest.PackageLength || total > SignedUpdateManifestValidator.MaximumPackageLength)
                        return UpdateStagingResult.Reject("package_size_mismatch");
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }
                if (total != manifest.PackageLength) return UpdateStagingResult.Reject("package_size_mismatch");
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                output.Flush(flushToDisk: true);
            }

            await using (var package = new FileStream(pendingPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                var validation = await SignedUpdateManifestValidator.ValidateAsync(manifest, package,
                    currentApplicationVersion, expectedPlatform, nowUtc, trustedPublicKeys, cancellationToken)
                    .ConfigureAwait(false);
                if (!validation.Accepted) return UpdateStagingResult.Reject(validation.Code);
            }

            try
            {
                if (File.Exists(targetPath) && IsReparsePoint(targetPath))
                    return UpdateStagingResult.Reject("staging_collision");
                File.Move(pendingPath, targetPath, overwrite: false);
            }
            catch (IOException) when (File.Exists(targetPath))
            {
                // A content-addressed target is idempotent only after its existing bytes validate
                // against the same trusted manifest. Never replace an untrusted or partial file.
                if (IsReparsePoint(targetPath)) return UpdateStagingResult.Reject("staging_collision");
                await using var existing = new FileStream(targetPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                var validation = await SignedUpdateManifestValidator.ValidateAsync(manifest, existing,
                    currentApplicationVersion, expectedPlatform, nowUtc, trustedPublicKeys, cancellationToken)
                    .ConfigureAwait(false);
                if (!validation.Accepted) return UpdateStagingResult.Reject("staging_collision");
                return new(true, "already_staged", new(manifest.PackageSha256, manifest.PackageLength,
                    manifest.Version, targetPath));
            }

            return new(true, "staged", new(manifest.PackageSha256, manifest.PackageLength, manifest.Version, targetPath));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return UpdateStagingResult.Reject("download_timeout");
        }
        catch (HttpRequestException)
        {
            return UpdateStagingResult.Reject("download_unavailable");
        }
        catch (IOException)
        {
            return UpdateStagingResult.Reject("staging_io_failure");
        }
        catch (UnauthorizedAccessException)
        {
            return UpdateStagingResult.Reject("staging_unavailable");
        }
        catch (OverflowException)
        {
            return UpdateStagingResult.Reject("package_size_mismatch");
        }
        finally
        {
            try { if (File.Exists(pendingPath)) File.Delete(pendingPath); }
            catch (IOException) { /* An interrupted cleanup is left for operator-managed staging cleanup. */ }
            catch (UnauthorizedAccessException) { /* Do not mask the original safe failure. */ }
        }
    }

    private static bool IsProtectedStagingDirectory(string? value, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value)) return false;
        try
        {
            var info = new DirectoryInfo(Path.GetFullPath(value));
            if (!info.Exists) return false;
            for (DirectoryInfo? current = info; current is not null; current = current.Parent)
                if ((current.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            fullPath = info.FullName;
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (ArgumentException) { return false; }
        catch (NotSupportedException) { return false; }
    }

    private static bool IsReparsePoint(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }
}
