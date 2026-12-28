using Gymvoryn.Domain.Common;
using Gymvoryn.Domain.Organizations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gymvoryn.Infrastructure.Persistence;

public abstract partial class GymContext
{
    protected override void OnModelCreating(ModelBuilder model)
    {
        ConfigureIdentity(model);
        var tenant = Entity<Tenant>(model, "Tenants");
        tenant.HasQueryFilter(x => x.Id == Scope);
        tenant.Property(x => x.Code).HasMaxLength(32);
        tenant.HasIndex(x => x.Code).IsUnique();
        tenant.ComplexProperty(x => x.Details, d =>
        {
            d.Property(x => x.Name).HasMaxLength(150);
            d.Property(x => x.ContactEmail).HasMaxLength(254);
            d.Property(x => x.Currency).HasMaxLength(3);
            d.Property(x => x.TimeZoneId).HasMaxLength(128);
        });

        var branch = Entity<Branch>(model, "Branches");
        branch.HasQueryFilter(x => x.TenantId == Scope);
        branch.Property(x => x.Code).HasMaxLength(32);
        branch.Property(x => x.Name).HasMaxLength(150);
        branch.Property(x => x.Address).HasMaxLength(300);
        branch.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        branch.HasOne<Tenant>("_tenant").WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        branch.Navigation("_tenant").AutoInclude();

        var install = Entity<Installation>(model, "Installations");
        install.HasQueryFilter(x => x.TenantId == Scope);
        install.Property(x => x.Name).HasMaxLength(100);
        install.HasOne<Branch>("_branch").WithMany()
            .HasForeignKey(x => new { x.TenantId, x.BranchId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        install.Navigation("_branch").AutoInclude();

        ConfigureMessage<InboxMessage>(model, "Inbox");
        ConfigureMessage<OutboxMessage>(model, "Outbox");
        var checkpoint = model.Entity<SyncCheckpoint>();
        checkpoint.ToTable("Checkpoints", t => t.HasCheckConstraint("valid_revision", "\"CloudRevision\" >= 0"));
        checkpoint.HasKey(x => new { x.TenantId, x.InstallationId });
        checkpoint.HasQueryFilter(x => x.TenantId == Scope);
        checkpoint.Property(x => x.CloudRevision).IsConcurrencyToken();
        checkpoint.HasOne<Installation>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.InstallationId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var audit = model.Entity<AuditEvent>();
        audit.ToTable("Audit", t => t.HasCheckConstraint("audit_values",
            """
            "Action" BETWEEN 1 AND 5 AND "Outcome" BETWEEN 1 AND 3 AND "Kind" BETWEEN 1 AND 3
            AND "ActorId" <> '00000000-0000-0000-0000-000000000000'
            AND "CorrelationId" <> '00000000-0000-0000-0000-000000000000'
            AND "EntityId" <> '00000000-0000-0000-0000-000000000000'
            """));
        audit.HasKey(x => x.Id);
        audit.Property(x => x.Id).ValueGeneratedNever();
        audit.HasQueryFilter(x => x.TenantId == Scope);
        audit.HasIndex(x => new { x.TenantId, x.CreatedAtUtc });
        audit.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }

    private static EntityTypeBuilder<T> Entity<T>(ModelBuilder model, string name) where T : BaseEntity
    {
        var entity = model.Entity<T>();
        entity.ToTable(name, t =>
        {
            t.HasCheckConstraint("valid_entity",
                """
                "Version" > 0 AND "Status" BETWEEN 1 AND 3 AND "Id" <> '00000000-0000-0000-0000-000000000000'
                """);
            if (typeof(T) != typeof(Installation))
                t.HasCheckConstraint("valid_code", """
                    "Code" ~ '^[A-Z0-9]([A-Z0-9-]*[A-Z0-9])?$'
                    """);
        });
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.Version).IsConcurrencyToken();
        return entity;
    }

    private void ConfigureMessage<T>(ModelBuilder model, string name) where T : Message
    {
        var message = model.Entity<T>();
        message.ToTable(name, t => t.HasCheckConstraint("valid_message",
            """
            "SchemaVersion" > 0 AND "Attempts" >= 0 AND "EntityVersion" > 0 AND "CloudRevision" >= 0
            AND "Kind" BETWEEN 1 AND 3 AND "State" BETWEEN 1 AND 4
            AND ("State" = 4) = ("AcknowledgedAtUtc" IS NOT NULL)
            AND "OperationId" <> '00000000-0000-0000-0000-000000000000'
            AND "EntityId" <> '00000000-0000-0000-0000-000000000000'
            """));
        message.HasKey(x => new { x.TenantId, x.OperationId });
        message.HasQueryFilter(x => x.TenantId == Scope);
        message.Property(x => x.State).IsConcurrencyToken();
        message.Property(x => x.Attempts).IsConcurrencyToken();
        message.HasIndex(x => new { x.TenantId, x.State, x.RetryAtUtc });
        message.HasOne<Installation>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.OriginInstallationId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
