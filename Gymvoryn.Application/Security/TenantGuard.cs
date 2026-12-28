using Gymvoryn.Application.Exceptions;

using Gymvoryn.Domain.Common;

namespace Gymvoryn.Application.Security;

public sealed class TenantGuard(Interfaces.ITenantContext? context = null)
{
    public Guid RequireTenantId() =>
        context?.TenantId is Guid id && id != Guid.Empty ? id : throw new MissingTenantException();

    // Compare with stored ownership only, never use a request ID as the context.
    public void RequireOwnership(Guid ownerId)
    {
        if (RequireTenantId() != ownerId)
            throw new ForbiddenException();
    }

    public void RequireForUpdate(TenantEntity entity, long expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(entity);
        RequireOwnership(entity.TenantId);
        if (entity.Version != expectedVersion)
            throw new ConcurrencyConflictException();
    }
}
