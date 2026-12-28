using Gymvoryn.Application.Security;
using Gymvoryn.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Gymvoryn.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddGymvorynApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<TenantGuard>();
        return services;
    }

    // Opt in only in a host with an authoritative registry and provisioning policy.
    public static IServiceCollection AddTenantProvisioning(this IServiceCollection services)
    {
        services.TryAddScoped<TenantRegistration>();
        return services;
    }
}
