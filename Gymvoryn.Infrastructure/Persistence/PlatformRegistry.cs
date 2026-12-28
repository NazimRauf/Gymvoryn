using Gymvoryn.Application.Services;
using Gymvoryn.Domain.Organizations;
using Npgsql;

namespace Gymvoryn.Infrastructure.Persistence;

// Only the trusted provisioning host may supply this separate data source.
// Neither business API registers this adapter.
public sealed class PlatformRegistry(NpgsqlDataSource platform) : ITenantRegistry
{
    public async Task<bool> TryRegisterAsync(Tenant tenant, CancellationToken cancellationToken)
    {
        await using var command = platform.CreateCommand("""
            INSERT INTO public."Tenants"
              ("Id","Code","Status","Details_Name","Details_ContactEmail","Details_Currency",
               "Details_TimeZoneId","CreatedAtUtc","Version")
            SELECT $1,$2,$3,$4,$5,$6,$7,$8,$9
            WHERE current_user = 'gym_platform' AND session_user = current_user
            ON CONFLICT ("Code") DO NOTHING
            """);
        foreach (var value in new object[] { tenant.Id, tenant.Code, (int)tenant.Status,
                     tenant.Details.Name, tenant.Details.ContactEmail, tenant.Details.Currency,
                     tenant.Details.TimeZoneId, tenant.CreatedAtUtc, tenant.Version })
            command.Parameters.AddWithValue(value);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }
}
