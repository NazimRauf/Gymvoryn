using Gymvoryn.Application.Security;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gymvoryn.Infrastructure.Identity;

internal interface IOfflineStaffVerifier
{
    Task<Gymvoryn.Licensing.StaffGrant?> Current(CancellationToken ct);
}

internal sealed partial class IdentityService(IdentityStore store, Credentials credentials, TimeProvider clock,
    RequestIdentity request, IInstallationVerifier? verifier = null, IOfflineStaffVerifier? staffVerifier = null)
{
    private DateTimeOffset Now => clock.GetUtcNow();
    private string? _presented;
    private Guid _scope;

    private Task<T> Run<T>(Guid scope, Func<IdentityWork, Task<T>> action, CancellationToken ct) =>
        store.Run(scope, request.OperationId, action, ct);

    internal static Guid Locate(bool platform, Guid? tenant)
    {
        if (platform && tenant is null) return Guid.Empty;
        if (!platform && tenant.HasValue && tenant != Guid.Empty) return tenant.Value;
        throw new AuthDenied();
    }

    private async Task<bool> Eligible(IdentityWork w, Account user)
    {
        if (!user.Active || user.LockedUntil > Now || !await w.ActiveTenant()) return false;
        if (!store.Local) return w.Platform == AccessRules.PlatformRole(user.Role);
        if (verifier is null || user.OfflineUntil is null || user.OfflineUntil <= Now ||
            user.OfflineUntil > Now.AddHours(24) || user.Role is not ("Receptionist" or "Trainer")) return false;

        var proof = await verifier.VerifyAsync(w.Ct);
        if (proof is null || proof.TenantId != w.Scope || proof.InstallationId != user.InstallationId ||
            proof.ExpiresUtc <= Now) return false;
        if (user.Role == "Receptionist")
        {
            var grant = staffVerifier == null ? null : await staffVerifier.Current(w.Ct);
            if (grant == null || grant.User != user.Id || grant.Role != user.Role || grant.Stamp != user.Stamp ||
                grant.Scope.Tenant != w.Scope || grant.Scope.Installation != proof.InstallationId ||
                grant.Scope.Generation != proof.CredentialVersion || grant.Scope.Branch != proof.BranchId ||
                grant.Until <= Now || grant.Issued > Now) return false;
        }
        return await w.Db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT FROM public."Installations" i JOIN public."Branches" b
              ON i."TenantId"=b."TenantId" AND i."BranchId"=b."Id"
              JOIN public.local_binding l ON l.tenant_id=i."TenantId" AND l.installation_id=i."Id"
              WHERE i."Id"={proof.InstallationId} AND i."BranchId"={proof.BranchId}
              AND i."Version"={proof.CredentialVersion} AND b."Status"=1 AND i."Status"=1
              AND EXISTS (SELECT FROM public."BranchGrants" g WHERE g."ScopeId"=i."TenantId"
              AND g."UserId"={user.Id} AND g."BranchId"=i."BranchId" AND g."Enabled")) AS "Value"
            """).SingleAsync(w.Ct);
    }

    private void Failure(IdentityWork w, Account? user)
    {
        w.Record("login.failed", user?.Id);
        if (user is null || user.LockedUntil > Now) return;
        if (++user.Failures >= 5)
        {
            user.LockedUntil = Now.AddMinutes(15);
            user.Failures = 0;
            user.Stamp = Guid.NewGuid();
            w.Record("account.locked", user.Id);
            w.Record("sessions.revoked", user.Id);
        }
    }

    internal async Task<Ticket> LoginAsync(bool platform, Login input, CancellationToken ct)
    {
        var scope = Locate(platform, input.TenantId);
        var login = Credentials.Normalize(input.LoginName);
        var result = await Run<Ticket?>(scope, async w =>
        {
            // Serialize failed-attempt counters and consumption of TOTP steps and recovery codes.
            var user = await w.Db.Set<Account>().FromSqlInterpolated($"""
                SELECT a.*, a.xmin FROM "Accounts" AS a
                WHERE "ScopeId"={scope} AND "Login"={login} FOR UPDATE
                """).SingleOrDefaultAsync(ct);
            if (!credentials.Verify(user, input.Password) || user is null || !await Eligible(w, user) ||
                !store.Local && !credentials.SecondFactor(user, input.Code, Now))
            {
                Failure(w, user);
                return null;
            }
            user.Failures = 0;
            user.LockedUntil = null;
            w.Actor = user.Id;
            w.Record("login.success", user.Id);
            if (input.Code?.Length == 64 && !store.Local) w.Record("recovery.consumed", user.Id);
            return Issue(w, user, Now.AddHours(store.Local ? 1 : 8));
        }, ct);
        return result ?? throw new AuthDenied();
    }

    private Ticket Issue(IdentityWork w, Account user, DateTimeOffset deadline)
    {
        var token = $"{w.Scope:N}.{Credentials.Random()}";
        var expiry = Now.AddMinutes(15);
        if (deadline < expiry) expiry = deadline;
        if (user.OfflineUntil is { } until && until < expiry) expiry = until;
        w.Db.Add(new AccessSession
        {
            ScopeId = w.Scope, Digest = Credentials.Digest(token), UserId = user.Id,
            Stamp = user.Stamp, Expires = expiry, Deadline = deadline
        });
        return new(token, expiry);
    }

    internal async Task<Principal> Authenticate(string token, bool platform, CancellationToken ct)
    {
        if (token.Length != 97 || token[32] != '.' || !Guid.TryParseExact(token[..32], "N", out _scope)
            || platform != (_scope == Guid.Empty)) throw new AuthDenied();
        _presented = token;
        var principal = await WithSession(async (w, user, _) =>
        {
            var grants = user.CustomId is Guid roleId
                ? (await w.Roles.SingleAsync(x => x.Id == roleId, ct)).Grants.Where(AccessRules.CanDelegate).ToArray()
                : AccessRules.Grants(user.Role);
            Guid[] branches = [];
            if (!platform)
            {
                branches = await w.Branches();
                if (user.Role != "GymOwner")
                {
                    var assigned = await w.Db.Set<BranchGrant>().Where(x => x.ScopeId == w.Scope &&
                        x.UserId == user.Id && x.Enabled).Select(x => x.BranchId).ToArrayAsync(ct);
                    branches = branches.Intersect(assigned).ToArray();
                }
                if (store.Local)
                {
                    var bound = await w.Db.Database.SqlQuery<Guid>($"""
                        SELECT "BranchId" AS "Value" FROM "Installations" WHERE "Id"={user.InstallationId!.Value}
                        """).SingleAsync(ct);
                    branches = branches.Where(b => b == bound).ToArray();
                }
            }
            return new Principal(user.Id, user.TenantId, user.Name, user.Role, grants, branches, user.InstallationId);
        }, ct);
        request.Principal = principal;
        return principal;
    }

    private Task<T> WithSession<T>(Func<IdentityWork, Account, AccessSession, Task<T>> action, CancellationToken ct)
    {
        var digest = Credentials.Digest(_presented ?? throw new AuthDenied());
        return Run(_scope, async w =>
        {
            var session = await w.Db.Set<AccessSession>().SingleOrDefaultAsync(x =>
                x.ScopeId == w.Scope && x.Digest == digest, ct);
            if (session is null || session.Revoked || session.Expires <= Now || session.Deadline <= Now)
                throw new AuthDenied();
            var user = await w.Accounts.SingleAsync(x => x.Id == session.UserId, ct);
            if (user.Stamp != session.Stamp || !await Eligible(w, user))
            {
                if (store.Local)
                {
                    // AuthDenied clears tracked changes. Persist revocation in the same denial transaction.
                    await w.Db.Set<AccessSession>().Where(x => x.ScopeId == w.Scope &&
                        x.UserId == user.Id && x.Stamp == session.Stamp && !x.Revoked)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Revoked, true), ct);
                    w.Actor = user.Id;
                }
                throw new AuthDenied();
            }
            w.Actor = user.Id;
            return await action(w, user, session);
        }, ct);
    }

    internal Task<Ticket?> End(bool renew, CancellationToken ct) => WithSession((w, user, session) =>
    {
        session.Revoked = true;
        w.Record(renew ? "session.rotated" : "logout", user.Id);
        return Task.FromResult(renew ? Issue(w, user, session.Deadline) : null);
    }, ct);

    internal Task Denied(CancellationToken ct) => WithSession((w, user, _) =>
    {
        w.Record("access.denied", user.Id);
        return Task.FromResult(true);
    }, ct);

    internal Task<object> History(CancellationToken ct) => WithSession<object>(async (w, actor, _) =>
        await w.Db.Set<SecurityEvent>().Where(e => e.ScopeId == w.Scope && e.Subject == actor.Id &&
            (e.Action == "login.success" || e.Action == "login.failed" || e.Action == "account.locked" ||
             e.Action == "logout" || e.Action == "recovery.consumed"))
            .OrderByDescending(e => e.AtUtc).Take(50).Select(e => new { e.Action, e.AtUtc }).ToListAsync(ct), ct);

    internal Task Change(ChangePassword input, CancellationToken ct) => WithSession((w, user, _) =>
    {
        if (!credentials.Verify(user, input.Current)) throw new AuthDenied();
        if (input.Current == input.Replacement) throw new InvalidInput();
        user.PasswordHash = credentials.Hash(user, input.Replacement);
        Revoke(w, user, "password.changed");
        return Task.FromResult(true);
    }, ct);

    private static void Revoke(IdentityWork w, Account user, string action)
    {
        user.Stamp = Guid.NewGuid();
        w.Record(action, user.Id);
        w.Record("sessions.revoked", user.Id);
    }
}
