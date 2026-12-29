using Gymvoryn.Application.Security;
using Gymvoryn.Licensing;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gymvoryn.Infrastructure.Identity;

// No runtime registration or HTTP route. Only a future trusted provisioning agent may supply this store.
internal sealed class OfflineProvisioning(IdentityStore setup, Credentials passwords, TimeProvider clock,
    IInstallationVerifier verifier)
{
    // Input lease must come from the protected installation license verifier.
    internal async Task ProvisionAuthorized(SignedStaffGrant authorization, Lease verifiedLease,
        IReadOnlyDictionary<string, string> trustedPins, string login, string name, string localPassword, CancellationToken ct)
    {
        var grant = authorization.Verify(verifiedLease, trustedPins, clock.GetUtcNow());
        if (grant.Role != "Receptionist") throw new AccessDenied();
        await Provision(grant.User, login, name, grant.Role, localPassword, grant.Until, ct, grant);
    }

    internal async Task Provision(Guid userId, string login, string name, string role, string localPassword,
        DateTimeOffset until, CancellationToken ct) => await Provision(userId, login, name, role, localPassword, until, ct, null);

    private async Task Provision(Guid userId, string login, string name, string role, string localPassword,
        DateTimeOffset until, CancellationToken ct, StaffGrant? grant)
    {
        var scope = grant?.Scope;
        var proof = await verifier.VerifyAsync(ct);
        var now = clock.GetUtcNow();
        if (!setup.Local || proof is null || proof.TenantId == Guid.Empty || userId == Guid.Empty ||
            (scope == null ? role != "Trainer" :
                scope.Tenant != proof.TenantId || scope.Installation != proof.InstallationId ||
                scope.Branch != proof.BranchId || scope.Generation != proof.CredentialVersion) || until <= now || until > now.AddHours(24) ||
            until > proof.ExpiresUtc) throw new AccessDenied();
        await setup.Run(proof.TenantId, Guid.NewGuid(), async w =>
        {
            if (!await w.ActiveTenant() || !await w.Db.Database.SqlQuery<bool>($"""
                SELECT EXISTS (SELECT FROM "Installations" WHERE "TenantId"={proof.TenantId}
                  AND "Id"={proof.InstallationId} AND "BranchId"={proof.BranchId}
                  AND "Version"={proof.CredentialVersion} AND "Status"=1) AS "Value"
                """).SingleAsync(ct)) throw new AccessDenied();
            var user = new Account
            {
                Id = userId, Role = role, ScopeId = proof.TenantId, TenantId = proof.TenantId,
                InstallationId = proof.InstallationId, Login = Credentials.Normalize(login),
                Name = Credentials.Text(name), Active = true, OfflineUntil = until
            };
            if (grant != null) user.Stamp = grant.Stamp;
            user.PasswordHash = passwords.Hash(user, localPassword);
            w.Db.Add(user);
            w.Db.Add(new BranchGrant { ScopeId = w.Scope, UserId = userId, BranchId = proof.BranchId });
            w.Record("offline.provisioned", userId);
            return true;
        }, ct, provisioning: true);
    }
}
