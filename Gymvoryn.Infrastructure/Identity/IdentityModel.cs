using Gymvoryn.Domain.Organizations;
using Microsoft.EntityFrameworkCore;

namespace Gymvoryn.Infrastructure.Persistence;

internal interface IIdentityRow
{
    Guid ScopeId { get; }
}

internal sealed class Account : IIdentityRow
{
    public Guid ScopeId { get; init; }
    public Guid? TenantId { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Login { get; init; }
    public required string Name { get; set; }
    public required string Role { get; set; }
    public Guid? CustomId { get; set; }
    public bool Active { get; set; }
    public string? PasswordHash { get; set; }
    public string? InviteHash { get; set; }
    public DateTimeOffset? InviteUntil { get; set; }
    public string? ProtectedSeed { get; set; }
    public long LastStep { get; set; } = -1;
    public string[] RecoveryHashes { get; set; } = [];
    public int Failures { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public Guid Stamp { get; set; } = Guid.NewGuid();
    public Guid? InstallationId { get; init; }
    public DateTimeOffset? OfflineUntil { get; set; }
    public uint Revision { get; set; }
}

internal sealed class CustomRole : IIdentityRow
{
    public Guid ScopeId { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; init; }
    public required string[] Grants { get; init; }
}

internal sealed class BranchGrant : IIdentityRow
{
    public Guid ScopeId { get; init; }
    public Guid UserId { get; init; }
    public Guid BranchId { get; init; }
    public bool Enabled { get; set; } = true;
    public uint Revision { get; set; }
}

internal sealed class AccessSession : IIdentityRow
{
    public Guid ScopeId { get; init; }
    public required string Digest { get; init; }
    public Guid UserId { get; init; }
    public Guid Stamp { get; init; }
    public DateTimeOffset Expires { get; init; }
    public DateTimeOffset Deadline { get; init; }
    public bool Revoked { get; set; }
    public uint Revision { get; set; }
}

internal sealed class SecurityEvent : IIdentityRow
{
    public Guid ScopeId { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid? Actor { get; init; }
    public Guid? Subject { get; init; }
    public Guid Correlation { get; init; }
    public required string Action { get; init; }
    public DateTimeOffset AtUtc { get; init; }
}

public abstract partial class GymContext
{
    private void ConfigureIdentity(ModelBuilder model)
    {
        var local = this is LocalDbContext;
        var user = model.Entity<Account>();
        user.ToTable("Accounts", t =>
        {
            t.HasCheckConstraint("membership", """
                ("TenantId" IS NULL AND "ScopeId" = '00000000-0000-0000-0000-000000000000'
                 AND "Role" IN ('SuperAdmin','PlatformAdministrator','SupportOperator'))
                OR ("TenantId" IS NOT NULL AND "TenantId" = "ScopeId"
                 AND "Role" IN ('GymOwner','Manager','Receptionist','Trainer','Accountant','Custom'))
                """);
            t.HasCheckConstraint("custom_link", """("Role" = 'Custom') = ("CustomId" IS NOT NULL)""");
            t.HasCheckConstraint("account_kind", local
                ? """
                  "TenantId" IS NOT NULL AND "InstallationId" IS NOT NULL AND "OfflineUntil" IS NOT NULL
                  AND "Role" IN ('Receptionist','Trainer') AND "ProtectedSeed" IS NULL AND "InviteHash" IS NULL
                  """
                : """
                  "InstallationId" IS NULL AND "OfflineUntil" IS NULL
                  AND (NOT "Active" OR ("ProtectedSeed" IS NOT NULL AND "PasswordHash" IS NOT NULL))
                  """);
        });
        user.HasKey(x => new { x.ScopeId, x.Id });
        user.Property(x => x.Revision).IsRowVersion();
        user.Property(x => x.Login).HasMaxLength(100);
        user.Property(x => x.Name).HasMaxLength(100);
        user.Property(x => x.Role).HasMaxLength(40);
        user.HasIndex(x => new { x.ScopeId, x.Login }).IsUnique();
        user.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        user.HasOne<CustomRole>().WithMany().HasForeignKey(x => new { x.ScopeId, x.CustomId }).OnDelete(DeleteBehavior.Restrict);
        user.HasOne<Installation>().WithMany().HasForeignKey(x => new { x.ScopeId, x.InstallationId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var role = model.Entity<CustomRole>();
        role.ToTable("CustomRoles");
        role.HasKey(x => new { x.ScopeId, x.Id });
        role.Property(x => x.Name).HasMaxLength(40);
        role.HasIndex(x => new { x.ScopeId, x.Name }).IsUnique();
        role.HasOne<Tenant>().WithMany().HasForeignKey(x => x.ScopeId).OnDelete(DeleteBehavior.Restrict);

        var grant = model.Entity<BranchGrant>();
        grant.ToTable("BranchGrants");
        grant.HasKey(x => new { x.ScopeId, x.UserId, x.BranchId });
        grant.Property(x => x.Revision).IsRowVersion();
        grant.HasOne<Account>().WithMany().HasForeignKey(x => new { x.ScopeId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        grant.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.ScopeId, x.BranchId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var session = model.Entity<AccessSession>();
        session.ToTable("AccessSessions");
        session.HasKey(x => new { x.ScopeId, x.Digest });
        session.Property(x => x.Digest).HasMaxLength(64);
        session.Property(x => x.Revision).IsRowVersion();
        session.HasOne<Account>().WithMany().HasForeignKey(x => new { x.ScopeId, x.UserId }).OnDelete(DeleteBehavior.Restrict);

        var audit = model.Entity<SecurityEvent>();
        audit.ToTable("SecurityEvents");
        audit.HasKey(x => new { x.ScopeId, x.Id });
        audit.Property(x => x.Action).HasMaxLength(50);
        audit.HasIndex(x => new { x.ScopeId, x.AtUtc });
    }

    internal Task<int> SaveIdentityAsync(Guid scope, CancellationToken ct)
    {
        if (Database.CurrentTransaction is null || ChangeTracker.Entries().Any(e =>
            e.State != EntityState.Unchanged && (e.Entity is not IIdentityRow row || row.ScopeId != scope ||
            e.State == EntityState.Deleted || e.Entity is SecurityEvent && e.State != EntityState.Added)))
            throw new InvalidOperationException("Invalid identity transaction.");
        return base.SaveChangesAsync(true, ct);
    }
}
