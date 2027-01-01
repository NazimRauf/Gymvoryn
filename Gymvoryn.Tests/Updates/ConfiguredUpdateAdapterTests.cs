using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Gymvoryn.Application.Updates;
using Gymvoryn.Infrastructure.Identity;

namespace Gymvoryn.Tests.Updates;

public sealed class ConfiguredUpdateAdapterTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Uri FeedUri = new("https://updates.example.test/channel/stable.json");
    private static readonly Uri PackageUri = new("https://updates.example.test/releases/gymvoryn.msi");

    [Fact]
    public async Task HttpsDiscoveryAcceptsBoundedSameOriginFeedWithSystemTransportContract()
    {
        using var signer = RSA.Create(3072);
        var signed = CreateSignedManifest(signer, [4, 2, 7]);
        var document = new UpdateFeedDocument(1, Guid.NewGuid(), signed.Manifest, PackageUri);
        var body = JsonSerializer.SerializeToUtf8Bytes(document, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var client = Client((request, _) => Task.FromResult(Response(HttpStatusCode.OK, FeedUri, body)));
        var discovery = new HttpsUpdateDiscovery(client, FeedUri);

        var offer = await discovery.DiscoverAsync(default);

        Assert.NotNull(offer);
        Assert.Equal(document.OfferId, offer!.OfferId);
        Assert.Equal(PackageUri, offer.PackageUri);
        Assert.Equal(FeedUri.GetLeftPart(UriPartial.Authority), offer.AuthenticatedSource);
    }

    [Fact]
    public async Task HttpsDiscoveryRejectsRedirectAndCrossOriginPackage()
    {
        using var redirected = Client((_, _) => Task.FromResult(Response(HttpStatusCode.OK,
            new Uri("https://other.example.test/feed.json"), [])));
        await Assert.ThrowsAsync<InvalidDataException>(() => new HttpsUpdateDiscovery(redirected, FeedUri)
            .DiscoverAsync(default));

        using var signer = RSA.Create(3072);
        var signed = CreateSignedManifest(signer, [1, 3, 5]);
        var document = new UpdateFeedDocument(1, Guid.NewGuid(), signed.Manifest,
            new Uri("https://cdn.example.test/releases/gymvoryn.msi"));
        var body = JsonSerializer.SerializeToUtf8Bytes(document, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var client = Client((_, _) => Task.FromResult(Response(HttpStatusCode.OK, FeedUri, body)));
        await Assert.ThrowsAsync<InvalidDataException>(() => new HttpsUpdateDiscovery(client, FeedUri)
            .DiscoverAsync(default));
    }

    [Fact]
    public async Task SignedPackageAdapterStagesAndRevalidatesOnlyTrustedPackageBytes()
    {
        using var signer = RSA.Create(3072);
        var packageBytes = Enumerable.Range(0, 4096).Select(x => (byte)(x % 251)).ToArray();
        var signed = CreateSignedManifest(signer, packageBytes);
        var trust = new Dictionary<string, byte[]> { [signed.Manifest.KeyId] = signer.ExportSubjectPublicKeyInfo() };
        using var directory = new TempDirectory();
        using var client = Client((request, _) => Task.FromResult(Response(HttpStatusCode.OK,
            request.RequestUri!, packageBytes)));
        var adapter = new SignedUpdatePackageStagerAdapter(new SignedUpdateStager(client),
            new FixedTimeProvider(Now), new SignedUpdatePackageStagerOptions(directory.Path, "1.2.0",
                "windows-x64", new Uri("https://updates.example.test/"), trust));
        var offer = new AuthenticatedUpdateOffer(Guid.NewGuid(), signed.Manifest, PackageUri,
            "https://updates.example.test");
        var record = new UpdateLifecycleRecord(Guid.NewGuid(), offer.OfferId, signed.Manifest, PackageUri,
            "1.2.0", "1.3.0", null, null, null, null, null, null, null, null,
            UpdateLifecycleStatus.Discovered, Now, 0, null, null);

        var staged = await adapter.StageAndVerifyAsync(record.OperationId, offer, default);
        var persisted = await adapter.RevalidateStagedAsync(record with
        {
            PackageSha256 = staged.Sha256,
            PackageLength = staged.Length,
            PackagePath = staged.ProtectedPath,
            Status = UpdateLifecycleStatus.ServicesStopped
        }, default);

        Assert.Equal(signed.Manifest.PackageSha256, staged.Sha256);
        Assert.Equal(packageBytes.Length, staged.Length);
        Assert.NotNull(persisted);
        Assert.Equal(staged.ProtectedPath, persisted!.ProtectedPath);
        Assert.Equal(packageBytes, await File.ReadAllBytesAsync(staged.ProtectedPath));

        await File.WriteAllBytesAsync(staged.ProtectedPath, [0, 0, 0]);
        Assert.Null(await adapter.RevalidateStagedAsync(record with
        {
            PackageSha256 = staged.Sha256,
            PackageLength = staged.Length,
            PackagePath = staged.ProtectedPath,
            Status = UpdateLifecycleStatus.ServicesStopped
        }, default));
    }

    private static (SignedUpdateManifest Manifest, byte[] Package) CreateSignedManifest(RSA signer, byte[] package)
    {
        var manifest = new SignedUpdateManifest(1, "Gymvoryn", "1.3.0", "1.2.0", "1.9.0",
            "windows-x64", package.Length, Convert.ToHexString(SHA256.HashData(package)), "synthetic-review-key",
            Now.AddMinutes(-1), Now.AddDays(1), "pending");
        var signature = signer.SignData(SignedUpdateManifestValidator.GetSigningPayload(manifest),
            HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        return (manifest with { SignatureBase64 = Convert.ToBase64String(signature) }, package);
    }

    private static HttpClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new DelegateHandler(send));

    private static HttpResponseMessage Response(HttpStatusCode status, Uri finalUri, byte[] body) => new(status)
    {
        Content = new ByteArrayContent(body),
        RequestMessage = new HttpRequestMessage(HttpMethod.Get, finalUri)
    };

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request, cancellationToken);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "gymvoryn-configured-update-tests-" + Guid.NewGuid().ToString("N"));

        public TempDirectory() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
