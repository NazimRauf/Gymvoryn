using System.Net;
using System.Net.Http.Json;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gymvoryn.Domain.Organizations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record LocalRequest(string OperatorCode, string Invitation, Guid? ConfirmBranch);
internal sealed record LocalResult(string Gym, string Branch, Guid BranchId, string Name, bool Bound);

public static class LocalActivation
{
    public static void MapLocalActivation(this WebApplication app) =>
        MapSetup(app, () => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

    internal static void MapSetup(WebApplication app, Func<HttpMessageHandler> transport)
    {
        app.MapPost("/api/v1/setup/activation", async (HttpContext context, LocalRequest input, CancellationToken ct) =>
        {
            var settings = app.Configuration;
            var secret = settings["Activation:OperatorCode"];
            if (!OperatingSystem.IsWindows() || context.Connection.RemoteIpAddress is not { } ip ||
                !IPAddress.IsLoopback(ip) || secret is not { Length: 64 } || !secret.All(char.IsAsciiHexDigit) ||
                input.OperatorCode is not { Length: 64 } || !CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(input.OperatorCode), Encoding.UTF8.GetBytes(secret))) throw new AccessDenied();
            var connection = settings.GetConnectionString("LocalSetup");
            if (string.IsNullOrWhiteSpace(connection) ||
                !Uri.TryCreate(settings["Activation:CloudOrigin"], UriKind.Absolute, out var origin) ||
                origin.Scheme != "https" || origin.UserInfo != "" || origin.PathAndQuery != "/" || origin.Fragment != "")
                throw new InstallationError("configuration");
            using var handler = transport();
            using var client = new HttpClient(handler) { BaseAddress = origin, Timeout = TimeSpan.FromSeconds(15) };
            try
            {
                return await Run(client, connection, input, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                throw new InstallationError("unavailable");
            }
        }).AllowAnonymous().RequireRateLimiting("credentials");
    }

    internal static string KeyName(string invitation) => "Gymvoryn-" + Credentials.Digest(invitation);

    [SupportedOSPlatform("windows")]
    private static ECDsaCng Key(string alias)
    {
        var provider = CngProvider.MicrosoftSoftwareKeyStorageProvider;
        using var key = CngKey.Exists(alias, provider) ? CngKey.Open(alias, provider) :
            CngKey.Create(CngAlgorithm.ECDsaP256, alias, new CngKeyCreationParameters
            {
                Provider = provider,
                ExportPolicy = CngExportPolicies.None,
                KeyUsage = CngKeyUsages.Signing
            });
        if (key.IsMachineKey || key.ExportPolicy != CngExportPolicies.None || key.Algorithm != CngAlgorithm.ECDsaP256)
            throw new AccessDenied();
        return new ECDsaCng(key);
    }

    private static async Task<T> Read<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            var reason = problem.TryGetProperty("reason", out var value) ? value.GetString() : null;
            throw new InstallationError(reason is "invalid-code" or "expired" or "used" or "revoked" or "suspended"
                or "inactive-site" ? reason : "incomplete");
        }
        return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw new InstallationError("incomplete");
    }

    [SupportedOSPlatform("windows")]
    internal static async Task<LocalResult> Run(HttpClient client, string connection, LocalRequest input, CancellationToken ct)
    {
        if (client.BaseAddress?.Scheme != "https" || input.Invitation is not { Length: 130 }) throw new InvalidInput();
        var parts = input.Invitation.Split('.');
        if (parts.Length != 3 || !Guid.TryParseExact(parts[0], "N", out var tenant) ||
            !Guid.TryParseExact(parts[1], "N", out var id) || parts[2].Length != 64 || !parts[2].All(char.IsAsciiHexDigit))
            throw new InstallationError("invalid-code");
        // Detect a previously assigned database before consuming a different cloud invitation.
        var setup = new IdentityStore(new StoreSettings(true, connection, null));
        await setup.Run(tenant, Guid.NewGuid(), async w =>
        {
            if (await w.Db.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT FROM public.local_binding
                    WHERE installation_id<>{id} OR public_key IS NULL) AS "Value"
                """).SingleAsync(ct)) throw new InstallationError("binding-conflict");
            return true;
        }, ct, provisioning: true, bindEmpty: true);
        var alias = KeyName(input.Invitation);
        var existing = CngKey.Exists(alias, CngProvider.MicrosoftSoftwareKeyStorageProvider);
        using var key = Key(alias);
        var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        Task<Snapshot> Exchange(string purpose) => Authenticate(client, key, tenant, id, purpose,
            purpose == "activate" ? parts[2] : null, ct);
        Snapshot data;
        if (input.ConfirmBranch != null) data = await Exchange("snapshot");
        else
        {
            try { data = await Exchange("activate"); }
            catch (InstallationError ex) when (existing && ex.Reason == "used")
            {
                data = await Exchange("snapshot");
            }
        }
        if (input.ConfirmBranch is Guid branch)
        {
            VerifySnapshot(data, tenant, id, branch, pub);
            await Bind(connection, data, alias, ct);
        }
        return new(data.Gym, data.Branch, data.BranchId, data.Name, input.ConfirmBranch != null);
    }

    internal static async Task<Snapshot> Authenticate(HttpClient client, ECDsa key, Guid tenant, Guid id,
        string purpose, string? secret, CancellationToken ct)
    {
        if (client.BaseAddress?.Scheme != "https") throw new AccessDenied();
        var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        const string root = "/api/v1/installation/";
        using var start = await client.PostAsJsonAsync(root + "challenge",
            new ChallengeRequest(tenant, id, pub, purpose, secret), ct);
        var challenge = await Read<Challenge>(start, ct);
        if (challenge.TenantId != tenant || challenge.InstallationId != id || challenge.Purpose != purpose ||
            challenge.BranchId == Guid.Empty || challenge.Nonce is not { Length: 64 }) throw new InstallationError("scope");
        var version = typeof(LocalActivation).Assembly.GetName().Version!.ToString();
        var signature = key.SignData(MachineCrypto.Payload(challenge, pub, version), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var proof = new MachineProof(challenge, pub, version, Convert.ToBase64String(signature));
        using var message = new HttpRequestMessage(HttpMethod.Post, root + purpose);
        if (purpose == "activate") message.Content = JsonContent.Create(proof);
        else message.Headers.Authorization = new("Installation",
            Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(proof, JsonSerializerOptions.Web)));
        using var response = await client.SendAsync(message, ct);
        var snapshot = await Read<Snapshot>(response, ct);
        VerifySnapshot(snapshot, tenant, id, challenge.BranchId, pub);
        return snapshot;
    }

    internal static void VerifySnapshot(Snapshot data, Guid tenant, Guid id, Guid branch, string key)
    {
        if (data.TenantId != tenant || data.InstallationId != id || data.BranchId != branch || data.PublicKey != key ||
            data.Version < 2 || data.ValidUntil <= DateTimeOffset.UtcNow) throw new InstallationError("scope");
        _ = new GymDetails(data.Gym, data.Email, data.Currency, data.Zone);
    }

    internal static Task<bool> Bind(string connection, Snapshot s, string alias, CancellationToken ct)
    {
        var setup = new IdentityStore(new StoreSettings(true, connection, null));
        return setup.Run(s.TenantId, Guid.NewGuid(), async w =>
        {
            var db = w.Db.Database;
            var t = s.TenantId;
            var id = s.InstallationId;
            var created = await db.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.local_binding(tenant_id,installation_id,key_name,public_key,preferences)
                VALUES({t},{id},{alias},{s.PublicKey},{s.Preferences}::jsonb) ON CONFLICT DO NOTHING
                """, ct);
            if (created == 1)
            {
                await db.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO public."Tenants" ("Id","Code","Status","Details_Name","Details_ContactEmail",
                       "Details_Currency","Details_TimeZoneId","CreatedAtUtc","Version")
                    VALUES({t},{s.Code},1,{s.Gym},{s.Email},{s.Currency},{s.Zone},now(),1)
                    """, ct);
                await db.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO public."Branches" ("Id","TenantId","Code","Name","Address","Status","Version","CreatedAtUtc")
                    VALUES({s.BranchId},{t},{s.BranchCode},{s.Branch},{s.Address},1,1,now())
                    """, ct);
                await db.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO public."Installations" ("Id","TenantId","BranchId","Name","Status","Version","CreatedAtUtc")
                    VALUES({id},{t},{s.BranchId},{s.Name},1,{s.Version},now())
                    """, ct);
                w.Record("installation.bound", id);
            }
            else
            {
                var current = await db.SqlQuery<long>($"""
                    SELECT i."Version" AS "Value" FROM public."Installations" i JOIN public.local_binding b
                      ON b.tenant_id=i."TenantId" AND b.installation_id=i."Id"
                    WHERE i."TenantId"={t} AND i."BranchId"={s.BranchId} AND i."Id"={id} AND i."Status"=1
                      AND b.public_key IS NOT NULL AND (i."Version"<{s.Version} OR b.public_key={s.PublicKey})
                    """).SingleOrDefaultAsync(ct);
                if (current == 0 || current > s.Version) throw new InstallationError("binding-conflict");
                if (current < s.Version)
                {
                    await db.ExecuteSqlInterpolatedAsync($"""
                        UPDATE public."Installations" SET "Version"={s.Version},"UpdatedAtUtc"=now()
                        WHERE "TenantId"={t} AND "Id"={id} AND "Version"={current}
                        """, ct);
                    await db.ExecuteSqlInterpolatedAsync($"""
                        UPDATE public.local_binding SET key_name={alias},public_key={s.PublicKey}
                        WHERE tenant_id={t} AND installation_id={id}
                        """, ct);
                    w.Record("installation.rekeyed", id);
                }
            }
            return true;
        }, ct, provisioning: true, bindEmpty: true);
    }
}
