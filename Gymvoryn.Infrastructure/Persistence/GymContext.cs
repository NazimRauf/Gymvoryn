using Gymvoryn.Application.Exceptions;
using Gymvoryn.Application.Interfaces;
using Gymvoryn.Application.Security;
using Gymvoryn.Domain.Common;
using Gymvoryn.Domain.Organizations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Gymvoryn.Infrastructure.Persistence;

public sealed class CloudDbContext(DbContextOptions<CloudDbContext> options, TenantGuard guard)
    : GymContext(options, guard);

public sealed class LocalDbContext(DbContextOptions<LocalDbContext> options, TenantGuard guard)
    : GymContext(options, guard);

public abstract partial class GymContext(DbContextOptions options, TenantGuard guard)
    : DbContext(options), IUnitOfWork
{
    private Guid? _bound;
    private IDbContextTransaction? _transaction;
    private bool _failed;
    private Guid Scope
    {
        get
        {
            var tenant = guard.RequireTenantId();
            if (_failed || _bound != tenant || _transaction is null || Database.CurrentTransaction != _transaction)
                throw new ForbiddenException();
            return tenant;
        }
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Installation> Installations => Set<Installation>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();
    public DbSet<SyncCheckpoint> Checkpoints => Set<SyncCheckpoint>();
    public DbSet<AuditEvent> Audit => Set<AuditEvent>();

    // All reads and writes for one operation share the same transaction.
    public async Task ExecuteAsync(Func<CancellationToken, Task> operation, CancellationToken ct = default)
    {
        var tenant = guard.RequireTenantId();
        if (_failed || _transaction != null || (_bound.HasValue && _bound != tenant))
            throw new ForbiddenException();
        _bound = tenant;
        await using var tx = await Database.BeginTransactionAsync(ct);
        _transaction = tx;
        try
        {
            var local = this is LocalDbContext;
            var role = local ? "gym_local" : "gym_cloud";
            var allowed = await Database.SqlQuery<bool>($"""
                SELECT current_user = {role} AND session_user = current_user
                  AND NOT rolbypassrls AND NOT rolsuper AND NOT rolcreaterole AND NOT rolcreatedb
                  AND NOT EXISTS (SELECT FROM pg_catalog.pg_auth_members WHERE member = r.oid)
                  AND NOT EXISTS (SELECT FROM pg_catalog.pg_class c WHERE c.relowner = r.oid
                      AND c.relnamespace = 'public'::regnamespace)
                  AS "Value" FROM pg_catalog.pg_roles r WHERE rolname = current_user
                """).SingleAsync(ct);
            if (!allowed) throw new ForbiddenException();

            await Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('gym.tenant_id', {tenant.ToString()}, true)", ct);
            if (local && !await Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT FROM public.local_binding WHERE tenant_id = {tenant}) AS "Value"
                """).SingleAsync(ct))
                throw new ForbiddenException();

            await operation(ct);
            _ = Scope;
            await tx.CommitAsync(ct);
        }
        catch
        {
            _failed = true;
            ChangeTracker.Clear();
            throw;
        }
        finally
        {
            _transaction = null;
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new NotSupportedException("Use asynchronous tenant transactions.");

    async Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) =>
        await SaveChangesAsync(cancellationToken);

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        if (_transaction is null)
        {
            var count = 0;
            await ExecuteAsync(async token => count = await SaveChangesAsync(acceptAllChangesOnSuccess, token), ct);
            return count;
        }

        ValidateWrites(Scope);
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            _failed = true;
            throw new ConcurrencyConflictException();
        }
    }

    private void ValidateWrites(Guid scope)
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached) continue;
            if (entry.State == EntityState.Deleted || entry.Entity is Tenant or Installation)
                throw new ForbiddenException();

            var owner = entry.Entity switch
            {
                TenantEntity entity => entity.TenantId,
                IScopedRecord record => record.TenantId,
                _ => Guid.Empty
            };
            if (owner != scope || entry.Property("TenantId").OriginalValue is not Guid original || original != scope)
                throw new ForbiddenException();

            if (entry.Entity is BaseEntity entityWithId)
            {
                if (entityWithId.Id == Guid.Empty) throw new ForbiddenException();
                if (entry.State == EntityState.Modified &&
                    (entityWithId.Version <= (long)entry.Property("Version").OriginalValue! ||
                     entry.Property("CreatedAtUtc").IsModified || entry.Property("Code").IsModified))
                    throw new ConcurrencyConflictException();
            }
            if (entry.Entity is Message message &&
                (message.OperationId == Guid.Empty || message.OriginInstallationId == Guid.Empty ||
                 message.EntityId == Guid.Empty || message.Kind == ResourceKind.Tenant && message.EntityId != scope))
                throw new ForbiddenException();

            if (entry.Entity is AuditEvent audit && (entry.State != EntityState.Added || audit.Id == Guid.Empty ||
                audit.ActorId == Guid.Empty || audit.EntityId == Guid.Empty || audit.CorrelationId == Guid.Empty ||
                audit.Kind == ResourceKind.Tenant && audit.EntityId != scope))
                throw new ForbiddenException();
            if (entry.Entity is SyncCheckpoint { InstallationId: var id } && id == Guid.Empty)
                throw new ForbiddenException();
            if (entry.Entity is SyncCheckpoint point &&
                point.CloudRevision < (long)entry.Property("CloudRevision").OriginalValue!)
                throw new ConcurrencyConflictException();
        }
    }
}
