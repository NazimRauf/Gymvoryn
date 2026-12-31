using System.Net;
using System.Security.Cryptography;
using Gymvoryn.Application.Updates;

namespace Gymvoryn.Tests.Updates;

public sealed class SignedUpdateStagerTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Uri PackageUri = new("https://updates.example.test/releases/package.gvu");

    [Fact]
    public async Task PublishesOnlyValidatedPackageAndReturnsIdempotentExistingStage()
    {
        using var signer = RSA.Create(3072);
        var bytes = new byte[] { 9, 1, 7, 3 };
        var manifest = CreateManifest(signer, bytes);
        var trust = new Dictionary<string, byte[]> { [manifest.KeyId] = signer.ExportSubjectPublicKeyInfo() };
        using var directory = new TempDirectory();
        using var client = CreateClient((request, _) => Task.FromResult(Response(request.RequestUri!, bytes)));
        var stager = new SignedUpdateStager(client);

        var first = await stager.StageAsync(PackageUri, manifest, "1.2.0", "windows-x64", Now, trust, directory.Path);
        var second = await stager.StageAsync(PackageUri, manifest, "1.2.0", "windows-x64", Now, trust, directory.Path);

        Assert.True(first.Accepted);
        Assert.Equal("staged", first.Code);
        Assert.NotNull(first.Package);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(first.Package!.LocalPath));
        Assert.True(second.Accepted);
        Assert.Equal("already_staged", second.Code);
        Assert.Single(Directory.GetFiles(directory.Path, "*.gvu"));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.pending", SearchOption.TopDirectoryOnly));
    }

    [Fact]
    public async Task RejectsRedirectAndLeavesNoPublishedOrPartialPackage()
    {
        using var signer = RSA.Create(3072);
        var bytes = new byte[] { 1, 2, 3 };
        var manifest = CreateManifest(signer, bytes);
        var trust = new Dictionary<string, byte[]> { [manifest.KeyId] = signer.ExportSubjectPublicKeyInfo() };
        using var directory = new TempDirectory();
        using var client = CreateClient((_, _) =>
        {
            var response = Response(new Uri("https://other.example.test/package.gvu"), bytes);
            return Task.FromResult(response);
        });

        var result = await new SignedUpdateStager(client).StageAsync(PackageUri, manifest,
            "1.2.0", "windows-x64", Now, trust, directory.Path);

        Assert.False(result.Accepted);
        Assert.Equal("redirect_rejected", result.Code);
        Assert.Empty(Directory.GetFiles(directory.Path));
    }

    [Fact]
    public async Task RejectsDigestMismatchAndRemovesPendingArtifact()
    {
        using var signer = RSA.Create(3072);
        var package = new byte[] { 5, 5, 5 };
        var wrongPackage = new byte[] { 6, 6, 6 };
        var manifest = CreateManifest(signer, package);
        var trust = new Dictionary<string, byte[]> { [manifest.KeyId] = signer.ExportSubjectPublicKeyInfo() };
        using var directory = new TempDirectory();
        using var client = CreateClient((request, _) => Task.FromResult(Response(request.RequestUri!, wrongPackage)));

        var result = await new SignedUpdateStager(client).StageAsync(PackageUri, manifest,
            "1.2.0", "windows-x64", Now, trust, directory.Path);

        Assert.False(result.Accepted);
        Assert.Equal("package_hash_mismatch", result.Code);
        Assert.Empty(Directory.GetFiles(directory.Path));
    }

    [Fact]
    public async Task RejectsNonHttpsAndReparsePointStagingDirectory()
    {
        using var signer = RSA.Create(3072);
        var package = new byte[] { 1 };
        var manifest = CreateManifest(signer, package);
        var trust = new Dictionary<string, byte[]> { [manifest.KeyId] = signer.ExportSubjectPublicKeyInfo() };
        using var directory = new TempDirectory();
        using var client = CreateClient((request, _) => Task.FromResult(Response(request.RequestUri!, package)));
        var stager = new SignedUpdateStager(client);

        var http = await stager.StageAsync(new Uri("http://updates.example.test/package.gvu"), manifest,
            "1.2.0", "windows-x64", Now, trust, directory.Path);
        Assert.Equal("update_uri_invalid", http.Code);

        var link = System.IO.Path.Combine(directory.Path, "link");
        try
        {
            Directory.CreateSymbolicLink(link, directory.Path);
            var reparse = await stager.StageAsync(PackageUri, manifest, "1.2.0", "windows-x64", Now, trust, link);
            Assert.Equal("staging_directory_unavailable", reparse.Code);
        }
        catch (PlatformNotSupportedException)
        {
            // Symbolic-link creation may be unavailable in restricted test environments.
        }
        catch (UnauthorizedAccessException)
        {
            // The test must not change host permissions to manufacture this case.
        }
    }

    private static SignedUpdateManifest CreateManifest(RSA signer, byte[] package)
    {
        var manifest = new SignedUpdateManifest(1, "Gymvoryn", "1.3.0", "1.2.0", "1.9.0",
            "windows-x64", package.Length, Convert.ToHexString(SHA256.HashData(package)), "release-test",
            Now.AddMinutes(-1), Now.AddDays(1), "pending");
        var signature = signer.SignData(SignedUpdateManifestValidator.GetSigningPayload(manifest),
            HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        return manifest with { SignatureBase64 = Convert.ToBase64String(signature) };
    }

    private static HttpResponseMessage Response(Uri finalUri, byte[] bytes) => new(HttpStatusCode.OK)
    {
        Content = new ByteArrayContent(bytes),
        RequestMessage = new HttpRequestMessage(HttpMethod.Get, finalUri)
    };

    private static HttpClient CreateClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new DelegateHandler(send));

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gymvoryn-update-" + Guid.NewGuid().ToString("N"));
        public TempDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
