using System.Diagnostics;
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
    public async Task RejectsNonHttpsBeforeSendingRequest()
    {
        using var directory = new TempDirectory();
        using var client = CreateClient((_, _) => throw new InvalidOperationException("A non-HTTPS request must not reach the transport."));
        var stager = new SignedUpdateStager(client);
        var manifest = new SignedUpdateManifest(1, "Gymvoryn", "1.3.0", "1.2.0", "1.9.0", "windows-x64",
            1, new string('0', 64), "unused", Now.AddMinutes(-1), Now.AddDays(1), "unused");

        var http = await stager.StageAsync(new Uri("http://updates.example.test/package.gvu"), manifest,
            "1.2.0", "windows-x64", Now, new Dictionary<string, byte[]>(), directory.Path);
        Assert.Equal("update_uri_invalid", http.Code);
        Assert.Empty(Directory.GetFiles(directory.Path));
        Assert.Empty(Directory.GetDirectories(directory.Path));
    }

    [WindowsJunctionFact]
    public async Task RejectsReparsePointStagingDirectoryBeforeSendingRequest()
    {
        using var destination = new TempDirectory();
        using var target = new TempDirectory();
        var junction = Path.Combine(destination.Path, "staging-junction");
        Assert.True(WindowsJunction.TryCreate(junction, target.Path, out var reason), reason);

        try
        {
            using var client = CreateClient((_, _) => throw new InvalidOperationException("The rejected junction must not reach the network."));
            var stager = new SignedUpdateStager(client);
            var result = await stager.StageAsync(PackageUri, new SignedUpdateManifest(1, "Gymvoryn", "1.3.0", "1.2.0",
                "1.9.0", "windows-x64", 1, new string('0', 64), "untrusted", Now.AddMinutes(-1), Now.AddDays(1), "bad"),
                "1.2.0", "windows-x64", Now, new Dictionary<string, byte[]>(), junction);

            Assert.False(result.Accepted);
            Assert.Equal("staging_directory_unavailable", result.Code);
        }
        finally
        {
            if (Directory.Exists(junction)) Directory.Delete(junction);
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

    internal static bool CanCreateJunction(out string reason)
    {
        if (!OperatingSystem.IsWindows())
        {
            reason = "reparse-point protection requires a Windows directory junction";
            return false;
        }
        using var parent = new TempDirectory();
        using var target = new TempDirectory();
        var junction = Path.Combine(parent.Path, "probe-junction");
        var created = WindowsJunction.TryCreate(junction, target.Path, out reason);
        if (created) Directory.Delete(junction);
        return created;
    }
}

/// <summary>Runs only when an ordinary temporary directory junction can be created safely.</summary>
public sealed class WindowsJunctionFactAttribute : FactAttribute
{
    public WindowsJunctionFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Reparse-point staging protection requires a Windows directory junction.";
            return;
        }

        if (!SignedUpdateStagerTests.CanCreateJunction(out var reason))
            Skip = $"Reparse-point protection test skipped: {reason}; the assertion was not exercised.";
    }
}

internal static class WindowsJunction
{
    internal static bool TryCreate(string junction, string target, out string reason)
    {
        reason = "junction_creation_unavailable";
        if (!OperatingSystem.IsWindows()) return false;

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                Arguments = $"/d /c mklink /J \"{junction}\" \"{target}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetTempPath()
            }
        };

        try
        {
            if (!process.Start()) return false;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(5000))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
                reason = "junction_creation_timeout";
                return false;
            }
            _ = stdout.GetAwaiter().GetResult();
            _ = stderr.GetAwaiter().GetResult();
            if (process.ExitCode != 0) return false;
            reason = "junction_created";
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            reason = "junction_creation_unavailable";
            return false;
        }
    }
}
