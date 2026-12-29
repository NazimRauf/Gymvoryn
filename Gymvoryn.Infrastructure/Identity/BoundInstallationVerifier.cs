using System.Runtime.Versioning;
using System.Security.Cryptography;
using Gymvoryn.Application.Security;
using Microsoft.EntityFrameworkCore;

namespace Gymvoryn.Infrastructure.Identity;

// For explicit enrollment by a trusted setup agent only. Never registered for interactive offline login.
[SupportedOSPlatform("windows")]
internal sealed class BoundInstallationVerifier(IdentityStore setup, Guid tenant, HttpClient cloud,
    TimeProvider clock) : IInstallationVerifier
{
    private sealed record Binding(Guid Id, Guid BranchId, long Version, string? Alias, string? PublicKey);

    public async Task<InstallationProof?> VerifyAsync(CancellationToken ct)
    {
        if (!setup.Local || tenant == Guid.Empty) throw new AccessDenied();
        var bound = await setup.Run(tenant, Guid.NewGuid(), w => w.Db.Database.SqlQuery<Binding>($"""
            SELECT i."Id",i."BranchId",i."Version",b.key_name AS "Alias",b.public_key AS "PublicKey"
            FROM public.local_binding b JOIN public."Installations" i ON i."Id"=b.installation_id
                AND i."TenantId"=b.tenant_id WHERE b.tenant_id={tenant} AND i."Status"=1
            """).SingleOrDefaultAsync(ct), ct, provisioning: true);
        if (bound?.Alias == null || !bound.Alias.StartsWith("Gymvoryn-", StringComparison.Ordinal) ||
            !CngKey.Exists(bound.Alias, CngProvider.MicrosoftSoftwareKeyStorageProvider)) return null;
        using var handle = CngKey.Open(bound.Alias, CngProvider.MicrosoftSoftwareKeyStorageProvider);
        if (handle.ExportPolicy != CngExportPolicies.None || handle.IsMachineKey) return null;
        using var key = new ECDsaCng(handle);
        if (Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()) != bound.PublicKey) return null;
        var data = await LocalActivation.Authenticate(cloud, key, tenant, bound.Id, "snapshot", null, ct);
        if (data.BranchId != bound.BranchId || data.Version != bound.Version || data.ValidUntil <= clock.GetUtcNow()) return null;
        var until = clock.GetUtcNow().AddHours(24);
        return new(bound.Id, tenant, bound.BranchId, bound.Version, data.ValidUntil < until ? data.ValidUntil : until);
    }
}
