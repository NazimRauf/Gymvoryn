using Gymvoryn.Application;
using Gymvoryn.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Gymvoryn.Infrastructure.Persistence;

public static class Registration
{
    public static IServiceCollection AddCloudStore(this IServiceCollection services, string? connection) =>
        AddStore<CloudDbContext>(services, connection, false);

    public static IServiceCollection AddLocalStore(this IServiceCollection services, string? connection) =>
        AddStore<LocalDbContext>(services, connection, true);

    private static IServiceCollection AddStore<T>(IServiceCollection services, string? connection, bool local)
        where T : GymContext
    {
        services.AddGymvorynApplication();
        services.AddDbContext<T>(options =>
        {
            if (!string.IsNullOrWhiteSpace(connection))
            {
                var settings = new NpgsqlConnectionStringBuilder(connection);
                if (settings.Username != (local ? "gym_local" : "gym_cloud"))
                    throw new InvalidOperationException("Restricted runtime credentials required.");
            }
            StoreOptions.Configure(options, connection, local);
        });
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<T>());
        return services;
    }

    public static async Task<bool> IsReadyAsync<T>(IServiceProvider services, CancellationToken ct)
        where T : GymContext
    {
        try
        {
            var db = services.GetRequiredService<T>();
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT current_user = $1 AND session_user = current_user AND NOT rolsuper
                  AND NOT rolbypassrls AND NOT rolcreaterole AND NOT rolcreatedb
                  AND NOT EXISTS (SELECT FROM pg_catalog.pg_auth_members WHERE member = r.oid)
                  AND (SELECT count(*) = 7 FROM pg_catalog.pg_class
                       WHERE relnamespace = 'public'::regnamespace AND relrowsecurity AND relforcerowsecurity
                       AND relowner <> r.oid AND has_table_privilege(oid,'SELECT')
                       AND relname IN ('Tenants','Branches','Installations','Inbox','Outbox','Checkpoints','Audit'))
                """ + (db is LocalDbContext ? " AND EXISTS(SELECT FROM public.local_binding)" : "") +
                " FROM pg_catalog.pg_roles r WHERE rolname = current_user";
            command.Parameters.AddWithValue(db is LocalDbContext ? "gym_local" : "gym_cloud");
            return await command.ExecuteScalarAsync(ct) is true;
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or ArgumentException or TimeoutException)
        {
            return false;
        }
    }
}
