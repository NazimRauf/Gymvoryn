using Gymvoryn.Application.Exceptions;
using Gymvoryn.Domain.Organizations;

namespace Gymvoryn.Application.Services;

// The authoritative store must insert atomically under a unique canonical code constraint.
public interface ITenantRegistry
{
    Task<bool> TryRegisterAsync(Tenant tenant, CancellationToken cancellationToken);
}

public interface ITenantProvisioningPolicy
{
    Task<bool> CanRegisterAsync(CancellationToken cancellationToken);
}

public sealed class TenantRegistration(ITenantProvisioningPolicy policy, ITenantRegistry registry)
{
    public async Task<Tenant> RegisterAsync(string code, GymDetails details,
        CancellationToken cancellationToken = default)
    {
        if (!await policy.CanRegisterAsync(cancellationToken))
            throw new ForbiddenException();

        var tenant = new Tenant(code, details);
        if (!await registry.TryRegisterAsync(tenant, cancellationToken))
            throw new BusinessRuleViolationException();

        return tenant;
    }
}
