using Gymvoryn.Application.Security;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed partial class IdentityService
{
    private static void RequireAdmin(Account actor)
    {
        if (actor.Role is not ("SuperAdmin" or "GymOwner")) throw new AccessDenied();
    }

    private static async Task<Account> Target(IdentityWork w, Account actor, Guid id)
    {
        RequireAdmin(actor);
        var user = await w.Accounts.SingleOrDefaultAsync(x => x.Id == id, w.Ct);
        if (user is null || user.Id == actor.Id || user.Role is "SuperAdmin" or "GymOwner")
            throw new AccessDenied();
        return user;
    }

    private static async Task Assign(IdentityWork w, Account user, Assignment input)
    {
        if (w.Platform)
        {
            if (input.Role is not ("PlatformAdministrator" or "SupportOperator") || input.CustomId != null)
                throw new AccessDenied();
        }
        else if (input.Role == "Custom")
        {
            if (!await w.Roles.AnyAsync(r => r.Id == input.CustomId, w.Ct)) throw new AccessDenied();
        }
        else if (!AccessRules.GymRole(input.Role) || input.Role == "GymOwner" || input.CustomId != null)
            throw new AccessDenied();
        user.Role = input.Role;
        user.CustomId = input.CustomId;
        w.Record("role.assigned", user.Id);
    }

    private Invitation StartEnrollment(IdentityWork w, Account user)
    {
        var token = Credentials.Random();
        user.Active = false;
        user.PasswordHash = null;
        user.InviteHash = Credentials.Digest(token);
        user.InviteUntil = Now.AddMinutes(30);
        user.ProtectedSeed = null;
        user.RecoveryHashes = [];
        user.LastStep = -1;
        user.Failures = 0;
        user.LockedUntil = null;
        Revoke(w, user, "enrollment.issued");
        return new(user.Id, token);
    }

    private static Account Create(IdentityWork w, Invite input) => new()
    {
        ScopeId = w.Scope, TenantId = w.Platform ? null : w.Scope,
        Login = Credentials.Normalize(input.LoginName), Name = Credentials.Text(input.Name), Role = input.Role
    };

    // Invoked only by the explicit offline operator command before the HTTP host starts.
    internal Task<Invitation> Bootstrap(Guid scope, string login, string name, CancellationToken ct) =>
        Run(scope, async w =>
        {
            if (store.Local || !await w.ActiveTenant()) throw new AccessDenied();
            await w.Db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({scope.ToString()},0))", ct);
            var previous = await w.Accounts.FirstOrDefaultAsync(ct);
            if (previous != null)
            {
                if (previous.Active || previous.PasswordHash != null || previous.InviteUntil is null ||
                    previous.InviteUntil > Now || previous.Login != Credentials.Normalize(login) ||
                    previous.Role is not ("GymOwner" or "SuperAdmin") || await w.Accounts.CountAsync(ct) != 1)
                    throw new AccessDenied();
                return StartEnrollment(w, previous);
            }
            var user = Create(w, new(login, name, w.Platform ? "SuperAdmin" : "GymOwner"));
            w.Db.Add(user);
            w.Record("bootstrap.created", user.Id);
            return StartEnrollment(w, user);
        }, ct);

    internal Task<Invitation> Register(Invite input, CancellationToken ct) => WithSession(async (w, actor, _) =>
    {
        RequireAdmin(actor);
        if(!w.Platform)await CommercialApi.RequireCapacity(w,w.Scope,false,Now,staff:true);
        var user = Create(w, input);
        await Assign(w, user, new(input.Role, input.CustomId));
        w.Db.Add(user);
        w.Record("user.created", user.Id);
        return StartEnrollment(w, user);
    }, ct);

    internal Task<Invitation> Reset(Guid id, CancellationToken ct) => WithSession(async (w, actor, _) =>
        StartEnrollment(w, await Target(w, actor, id)), ct);

    internal Task<T> EnrollmentStep<T>(bool platform, Enrollment? invitation,
        Func<Account, IdentityWork, T> action, CancellationToken ct)
    {
        if (invitation is null || invitation.Token is not { Length: 64 } || store.Local) throw new AuthDenied();
        return Run(Locate(platform, invitation.TenantId), async w =>
        {
            var user = await w.Accounts.SingleOrDefaultAsync(x => x.Id == invitation.UserId, ct);
            if (user is null || user.Active || user.InviteHash != Credentials.Digest(invitation.Token) ||
                user.InviteUntil is null || user.InviteUntil <= Now || !await w.ActiveTenant())
                throw new AuthDenied();
            return action(user, w);
        }, ct);
    }

    internal Task<string> Enroll(bool platform, Enrollment input, CancellationToken ct) =>
        EnrollmentStep(platform, input, (user, w) =>
        {
            w.Record("mfa.enrollment.started", user.Id);
            return credentials.Enroll(user);
        }, ct);

    internal Task<string[]> Activate(bool platform, Activation input, CancellationToken ct) =>
        EnrollmentStep(platform, input.Invitation, (user, w) =>
        {
            if (!credentials.SecondFactor(user, input.Code, Now)) throw new AuthDenied();
            user.PasswordHash = credentials.Hash(user, input.Password);
            user.InviteHash = null;
            user.InviteUntil = null;
            user.Active = true;
            var codes = RecoveryCodes(user);
            w.Record("mfa.verified", user.Id);
            w.Record("account.activated", user.Id);
            return codes;
        }, ct);

    private static string[] RecoveryCodes(Account user)
    {
        var codes = Enumerable.Range(0, 8).Select(_ => Credentials.Random()).ToArray();
        user.RecoveryHashes = codes.Select(Credentials.Digest).ToArray();
        return codes;
    }

    internal Task<string[]> ReplaceCodes(RecoveryRequest input, CancellationToken ct) =>
        WithSession((w, user, _) =>
        {
            if (store.Local || input.Code is not { Length: 6 } || !credentials.Verify(user, input.Password) ||
                !credentials.SecondFactor(user, input.Code, Now)) throw new AuthDenied();
            Revoke(w, user, "recovery.rotated");
            return Task.FromResult(RecoveryCodes(user));
        }, ct);

    internal Task Update(Guid id, string operation, CancellationToken ct) => WithSession(async (w, actor, _) =>
    {
        var user = await Target(w, actor, id);
        switch (operation)
        {
            case "activate" when user.PasswordHash != null && user.ProtectedSeed != null:
                user.Active = true;
                break;
            case "deactivate": user.Active = false; break;
            case "lock": user.LockedUntil = Now.AddYears(100); break;
            case "unlock": user.LockedUntil = null; user.Failures = 0; break;
            case "revoke": break;
            default: throw new InvalidInput();
        }
        Revoke(w, user, "account." + operation);
        return true;
    }, ct);

    internal Task Rename(Profile profile, CancellationToken ct) => WithSession((w, actor, _) =>
    {
        actor.Name = Credentials.Text(profile.Name);
        w.Record("profile.updated", actor.Id);
        return Task.FromResult(true);
    }, ct);

    internal Task UsersRole(Guid id, Assignment role, CancellationToken ct) => WithSession(async (w, actor, _) =>
    {
        var user = await Target(w, actor, id);
        await Assign(w, user, role);
        Revoke(w, user, "permissions.changed");
        return true;
    }, ct);

    internal Task Branch(Guid id, Guid branch, bool enabled, CancellationToken ct) => WithSession(async (w, actor, _) =>
    {
        var user = await Target(w, actor, id);
        if (w.Platform || !(await w.Branches()).Contains(branch)) throw new AccessDenied();
        var grant = await w.Db.Set<BranchGrant>().SingleOrDefaultAsync(x =>
            x.ScopeId == w.Scope && x.UserId == id && x.BranchId == branch, ct);
        if (grant is null) w.Db.Add(new BranchGrant { ScopeId = w.Scope, UserId = id, BranchId = branch, Enabled = enabled });
        else grant.Enabled = enabled;
        Revoke(w, user, enabled ? "branch.granted" : "branch.removed");
        return true;
    }, ct);

    internal Task<Guid> AddRole(RoleInput input, CancellationToken ct) => WithSession((w, actor, _) =>
    {
        RequireAdmin(actor);
        var name = Credentials.Text(input.Name, 40).ToUpperInvariant();
        if (w.Platform || input.Permissions is not { Length: > 0 and <= 64 } ||
            input.Permissions.Any(p => !AccessRules.CanDelegate(p)) ||
            SystemNames.Any(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new AccessDenied();
        var role = new CustomRole { ScopeId = w.Scope, Name = name, Grants = input.Permissions.Distinct().ToArray() };
        w.Db.Add(role);
        w.Record("role.created", role.Id);
        return Task.FromResult(role.Id);
    }, ct);

    private static readonly string[] SystemNames = ["SuperAdmin","PlatformAdministrator","SupportOperator",
        "GymOwner","Manager","Receptionist","Trainer","Accountant","Custom"];

    internal Task<object> RolesList(CancellationToken ct) => WithSession<object>(async (w, actor, _) =>
    {
        RequireAdmin(actor);
        var builtIn = SystemNames.Where(n => w.Platform ? AccessRules.PlatformRole(n) : AccessRules.GymRole(n))
            .Select(name => new { name, permissions = AccessRules.Grants(name) }).ToArray();
        if (w.Platform) return new { builtIn };
        var custom = await w.Roles.Select(x => new { x.Id, x.Name, x.Grants }).ToListAsync(ct);
        return new { builtIn, custom };
    }, ct);

    internal Task<object> Users(CancellationToken ct) => WithSession<object>(async (w, actor, _) =>
    {
        RequireAdmin(actor);
        return await w.Accounts.OrderBy(x => x.Login).Select(x =>
            new { x.Id, x.Login, x.Name, x.Role, x.CustomId, x.Active, x.LockedUntil }).ToArrayAsync(ct);
    }, ct);
}
