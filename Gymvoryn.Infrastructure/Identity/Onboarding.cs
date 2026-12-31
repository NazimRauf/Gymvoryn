using System.Text.Json;
using Gymvoryn.Domain.Organizations;
using Microsoft.EntityFrameworkCore;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record GymInput(string Name, string Email, string Currency, string Zone, GymPreferences Preferences, Guid? DefaultBranch = null)
{
    internal GymDetails Validate()
    {
        if (Preferences is null) throw new InvalidInput();
        return new(Name, Email, Currency, Zone);
    }
}

internal sealed record BranchInput(string Code, string Name, string Address, string? Phone, string? TimeZoneId = null);

internal static class BranchTimeZone
{
    internal static string? Validate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var id = value.Trim();
        if (id.Length is < 1 or > 128 || !TimeZoneInfo.TryFindSystemTimeZoneById(id, out _))
            throw new InvalidInput();
        return id;
    }
}
internal sealed record GymRegistration(Guid OperationId, string Code, GymInput Gym,
    BranchInput Branch, string OwnerLogin, string OwnerName);
internal sealed record Registered(Guid TenantId, Guid BranchId, Invitation Invitation);

internal sealed partial class IdentityService
{
    private static async Task ScopeBranches(IdentityWork w, Guid id)
    {
        if (id == Guid.Empty || !w.Platform && id != w.Scope) throw new AccessDenied();
        if (w.Platform)
            await w.Db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('gym.tenant_id',{id.ToString()},true)", w.Ct);
    }

    private static async Task InsertBranch(IdentityWork w, Branch branch, string? phone, string? timeZoneId = null)
    {
        if (phone != null) phone = GymPreferences.ValidatePhone(phone);
        timeZoneId = BranchTimeZone.Validate(timeZoneId);
        await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public."Branches" ("Id","TenantId","Name","Code","Address","Status","Version","CreatedAtUtc",phone,time_zone_id)
            VALUES ({branch.Id},{branch.TenantId},{branch.Name},{branch.Code},{branch.Address},1,
                {branch.Version},{branch.CreatedAtUtc},{phone},{timeZoneId})
            """, w.Ct);
        w.Record("branch.created", branch.Id);
    }

    internal Task<Registered> Onboard(GymRegistration input, CancellationToken ct) =>
        WithSession(async (w, actor, _) =>
        {
            if (!w.Platform || actor.Role != "SuperAdmin" || store.Local) throw new AccessDenied();
            if (input.OperationId == Guid.Empty || input.Gym == null || input.Branch == null ||
                string.IsNullOrWhiteSpace(input.Branch.Code)) throw new InvalidInput();
            var details = input.Gym.Validate();
            var gym = new Tenant(input.Code, details);
            var branch = gym.OpenBranch(input.Branch.Name, input.Branch.Address, input.Branch.Code);
            var owner = Create(new IdentityWork(w.Db, gym.Id, request.OperationId, ct),
                new(input.OwnerLogin, input.OwnerName, "GymOwner"));
            var invitation = StartEnrollment(w, owner);
            var preferences = JsonSerializer.Serialize(input.Gym.Preferences, JsonSerializerOptions.Web);
            await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public."Tenants" ("Id","Code","Status","Details_Name","Details_ContactEmail",
                    "Details_Currency","Details_TimeZoneId","CreatedAtUtc","Version",preferences,founding_owner,operation_id,default_branch)
                VALUES ({gym.Id},{gym.Code},1,{details.Name},{details.ContactEmail},{details.Currency},
                    {details.TimeZoneId},{gym.CreatedAtUtc},{gym.Version},{preferences}::jsonb,{owner.Id},{input.OperationId},{branch.Id})
                """, ct);
            await ScopeBranches(w, gym.Id);
            await InsertBranch(w, branch, input.Branch.Phone, input.Branch.TimeZoneId);
            await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public."Accounts" ("ScopeId","TenantId","Id","Login","Name","Role","Active",
                    "InviteHash","InviteUntil","LastStep","RecoveryHashes","Failures","Stamp")
                VALUES ({gym.Id},{gym.Id},{owner.Id},{owner.Login},{owner.Name},'GymOwner',false,
                    {owner.InviteHash},{owner.InviteUntil},-1,ARRAY[]::text[],0,{owner.Stamp})
                """, ct);
            w.Record("tenant.created", gym.Id);
            w.Record("owner.provisioned", owner.Id);
            return new Registered(gym.Id, branch.Id, invitation);
        }, ct);
}
