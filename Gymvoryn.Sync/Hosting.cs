using Gymvoryn.Infrastructure.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

namespace Gymvoryn.Sync;

public static class Hosting
{
    public static void MapCloudSync(this WebApplication app)
    {
        app.MapReports();
        app.MapPost("/api/v1/installation/sync", async (HttpContext http, Transfer input, StoreSettings settings,
            IDataProtectionProvider keys, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = (Snapshot)http.Items[typeof(Snapshot)]!;
            return await new CloudEngine(settings.Connection!, keys, clock).Process(scope, input, ct);
        }).RequireAuthorization("installation.sync").RequireRateLimiting("credentials");
    }
}

internal sealed class Transport(HttpClient client, Binding scope, ECDsa key)
{
    internal async Task<Reply> Send(Transfer input, CancellationToken ct)
    {
        var reply = await Exchange<Reply>("sync", JsonSerializer.SerializeToUtf8Bytes(input, Protocol.Json), ct);
        if (reply.Scope != scope) throw new InvalidDataException();
        return reply;
    }

    internal Task<MemberPage> Members(MemberRequest input,CancellationToken ct)=>Exchange<MemberPage>("members",JsonSerializer.SerializeToUtf8Bytes(input,Protocol.Json),ct);
    internal Task<SignedResponse> Refresh(CancellationToken ct) => Exchange<SignedResponse>("license", "{}"u8.ToArray(), ct);

    private async Task<T> Exchange<T>(string purpose, byte[] bytes, CancellationToken ct) where T : class
    {
        if (client.BaseAddress?.Scheme != "https") throw new InvalidOperationException();
        var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        const string path = "/api/v1/installation/";
        using var challenge = await client.PostAsJsonAsync(path + "challenge",
            new ChallengeRequest(scope.Tenant, scope.Installation, pub, purpose, null), ct);
        challenge.EnsureSuccessStatusCode();
        var c = await challenge.Content.ReadFromJsonAsync<Challenge>(ct) ?? throw new InvalidDataException();
        if (c.Purpose != purpose || new Binding(c.TenantId, c.InstallationId, c.BranchId, c.Version) != scope ||
            c.Nonce.Length != 64) throw new InvalidDataException();
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var build = typeof(Transport).Assembly.GetName().Version!.ToString();
        var signature = key.SignData(MachineCrypto.Payload(c, pub, build, hash), HashAlgorithmName.SHA256);
        var proof = new MachineProof(c, pub, build, Convert.ToBase64String(signature), hash);
        using var message = new HttpRequestMessage(HttpMethod.Post, path + purpose) { Content = new ByteArrayContent(bytes) };
        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        message.Headers.Authorization = new("Installation", Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(proof, Protocol.Json)));
        using var response = await client.SendAsync(message, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(Protocol.Json, ct) ?? throw new InvalidDataException();
    }
}
