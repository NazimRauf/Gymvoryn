using System.Security.Cryptography;
using System.Text;
using Gymvoryn.Domain.Organizations;
using Microsoft.EntityFrameworkCore;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed class InstallationError(string reason) : Exception
{
    internal string Reason => reason;
}

internal sealed record ChallengeRequest(Guid TenantId, Guid InstallationId, string PublicKey, string Purpose, string? Code);
internal sealed record Challenge(Guid TenantId, Guid InstallationId, Guid BranchId, string Purpose, long Version, string Nonce);
internal sealed record MachineProof(Challenge Challenge, string PublicKey, string AppVersion, string Signature, string? BodyHash = null);
internal sealed record Snapshot(Guid TenantId, Guid InstallationId, Guid BranchId, long Version, string Name,
    string Gym, string Code, string Email, string Currency, string Zone, string? Preferences,
    string Branch, string BranchCode, string Address, string PublicKey, DateTimeOffset ValidUntil);

internal static class MachineCrypto
{
    internal static ECDsa Open(string? encoded)
    {
        if (encoded is not { Length: 124 }) throw new AuthDenied();
        var key = ECDsa.Create();
        try
        {
            var bytes = Convert.FromBase64String(encoded);
            key.ImportSubjectPublicKeyInfo(bytes, out var count);
            if (count != bytes.Length || key.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7" ||
                Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()) != encoded) throw new AuthDenied();
            return key;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or AuthDenied or ArgumentException)
        {
            key.Dispose();
            throw new AuthDenied();
        }
    }

    internal static byte[] Payload(Challenge c, string key, string app, string? bodyHash = null) =>
        Encoding.UTF8.GetBytes(FormattableString.Invariant(
            $"Gymvoryn/v1|{c.Purpose}|{c.TenantId:N}|{c.InstallationId:N}|{c.BranchId:N}|{c.Version}|{c.Nonce}|{key}|{app}") + (bodyHash == null ? "" : "|" + bodyHash));

    internal static void Verify(MachineProof proof)
    {
        if (proof.Challenge is not { Nonce.Length: 64 } || proof.Signature is not { Length: 88 } ||
            proof.AppVersion is not { Length: > 0 and <= 40 } ||
            proof.AppVersion.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '+'))) throw new AuthDenied();
        using var key = Open(proof.PublicKey);
        Span<byte> signature = stackalloc byte[64];
        if (!Convert.TryFromBase64String(proof.Signature, signature, out var count) || count != 64 ||
            !key.VerifyData(Payload(proof.Challenge, proof.PublicKey, proof.AppVersion, proof.BodyHash), signature,
                HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) throw new AuthDenied();
    }
}

internal sealed partial class IdentityService
{
    private async Task<Machine> LookupMachine(IdentityWork w, Guid tenant, Guid id)
    {
        if (!w.Platform || store.Local || tenant == Guid.Empty || id == Guid.Empty) throw new AuthDenied();
        await ScopeBranches(w, tenant);
        var row = await Machines(w, tenant).SingleOrDefaultAsync(x => x.Id == id, w.Ct) ?? throw new InstallationError("invalid-code");
        if (row.Status is InstallationStatus.Revoked or InstallationStatus.Replaced) throw new InstallationError("revoked");
        if (row.Status == InstallationStatus.Suspended) throw new InstallationError("suspended");
        await RequireLiveSite(w, tenant, row.BranchId);
        return row;
    }

    internal Task<Challenge> IssueChallenge(ChallengeRequest input, CancellationToken ct) => Run(Guid.Empty, async w =>
    {
        using var key = MachineCrypto.Open(input.PublicKey);
        var t = input.TenantId;
        var id = input.InstallationId;
        var row = await LookupMachine(w, t, id);
        if (input.Purpose == "activate")
        {
            if (row.Status != InstallationStatus.Pending) throw new InstallationError("used");
            if (row.Deadline is null || row.Deadline <= Now) throw new InstallationError("expired");
            if (input.Code is not { Length: 64 } || input.PublicKey == row.PublicKey ||
                !await w.Db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT FROM public.installation_keys WHERE tenant={t} AND installation={id}
                        AND invitation={Credentials.Digest(input.Code)}) AS "Value"
                    """).SingleAsync(ct)) throw new InstallationError("invalid-code");
        }
        else if (input.Purpose is not ("health" or "snapshot" or "sync" or "license" or "members") || row.Status != InstallationStatus.Active ||
            row.PublicKey != input.PublicKey || row.ValidUntil is null || row.ValidUntil <= Now) throw new AuthDenied();
        var nonce = Credentials.Random();
        await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.installation_challenges(tenant,installation,nonce,purpose,version,public_key,expires)
            VALUES({t},{id},{Credentials.Digest(nonce)},{input.Purpose},{row.Version},{input.PublicKey},{Now.AddSeconds(60)})
            """, ct);
        return new Challenge(t, id, row.BranchId, input.Purpose, row.Version, nonce);
    }, ct);

    internal Task<Snapshot> AcceptProof(MachineProof proof, string purpose, CancellationToken ct)
    {
        MachineCrypto.Verify(proof);
        var c = proof.Challenge;
        if (purpose != c.Purpose) throw new AuthDenied();
        return Run(Guid.Empty, async w =>
        {
            var t = c.TenantId;
            var id = c.InstallationId;
            var db = w.Db.Database;
            var row = await LookupMachine(w, t, id);
            if (row.BranchId != c.BranchId || row.Version != c.Version) throw new AuthDenied();
            var locked = await db.SqlQuery<long>($"""
                SELECT "Version" AS "Value" FROM public."Installations"
                WHERE "TenantId"={t} AND "Id"={id} FOR UPDATE
                """).ToArrayAsync(ct);
            if (locked.Single() != c.Version) throw new AuthDenied();
            var now = Now;
            if (await db.ExecuteSqlInterpolatedAsync($"""
                UPDATE public.installation_challenges SET used=true WHERE tenant={t} AND installation={id}
                  AND nonce={Credentials.Digest(c.Nonce)} AND purpose={purpose} AND version={c.Version}
                  AND public_key={proof.PublicKey} AND expires>{now} AND NOT used
                """, ct) != 1) throw new AuthDenied();
            if (purpose == "activate")
            {
                if (row.Status != InstallationStatus.Pending || row.Deadline is null || row.Deadline <= now)
                    throw new InstallationError("expired");
                Check(await db.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public.installation_keys SET public_key={proof.PublicKey},activated={now},valid_until={now.AddDays(90)},
                      invitation=NULL,deadline=NULL WHERE tenant={t} AND installation={id} AND deadline>{now} AND invitation IS NOT NULL
                    """, ct));
                Check(await db.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public."Installations" SET "Status"=1,"Version"="Version"+1,"UpdatedAtUtc"={now}
                    WHERE "TenantId"={t} AND "Id"={id} AND "Version"={c.Version} AND "Status"=4
                    """, ct));
            }
            else if (row.Status != InstallationStatus.Active || row.PublicKey != proof.PublicKey ||
                row.ValidUntil is null || row.ValidUntil <= now) throw new AuthDenied();
            Check(await db.ExecuteSqlInterpolatedAsync($"""
                UPDATE public.installation_keys SET last_seen={now},app_version={proof.AppVersion}
                WHERE tenant={t} AND installation={id} AND public_key={proof.PublicKey}
                """, ct));
            w.Record("installation." + purpose, id);
            return await db.SqlQuery<Snapshot>($"""
                SELECT i."TenantId",i."Id" AS "InstallationId",i."BranchId",i."Version",i."Name",
                    t."Details_Name" AS "Gym",t."Code",t."Details_ContactEmail" AS "Email",
                    t."Details_Currency" AS "Currency",t."Details_TimeZoneId" AS "Zone",t.preferences::text AS "Preferences",
                    b."Name" AS "Branch",b."Code" AS "BranchCode",b."Address",k.public_key AS "PublicKey",k.valid_until AS "ValidUntil"
                FROM public."Installations" i JOIN public."Tenants" t ON i."TenantId"=t."Id"
                JOIN public."Branches" b ON b."TenantId"=t."Id" AND b."Id"=i."BranchId"
                JOIN public.installation_keys k ON k.tenant=t."Id" AND k.installation=i."Id"
                WHERE i."TenantId"={t} AND i."Id"={id} AND t."Status"=1 AND b."Status"=1 AND i."Status"=1
                """).SingleAsync(ct);
        }, ct);
    }
}
