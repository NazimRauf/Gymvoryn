using Gymvoryn.Application.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;

namespace Gymvoryn.Infrastructure.Persistence;

public static class StoreOptions
{
    public static void Configure(DbContextOptionsBuilder options, string? connection, bool local)
    {
        if (!string.IsNullOrWhiteSpace(connection))
        {
            var settings = new NpgsqlConnectionStringBuilder(connection);
            if (settings.NoResetOnClose || settings.Multiplexing || settings.IncludeErrorDetail ||
                settings.LogParameters || !string.IsNullOrEmpty(settings.Options))
                throw new InvalidOperationException("Unsafe database configuration.");
            if (settings.Host is not ("localhost" or "127.0.0.1" or "::1") &&
                settings.SslMode != SslMode.VerifyFull)
                throw new InvalidOperationException("Remote databases require verified TLS.");
        }
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable(local ? "__LocalHistory" : "__CloudHistory"));
    }
}

public sealed class CloudFactory : IDesignTimeDbContextFactory<CloudDbContext>
{
    public CloudDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CloudDbContext>();
        StoreOptions.Configure(options, Environment.GetEnvironmentVariable("GYM_CLOUD_MIGRATION"), false);
        return new(options.Options, new TenantGuard());
    }
}

public sealed class LocalFactory : IDesignTimeDbContextFactory<LocalDbContext>
{
    public LocalDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LocalDbContext>();
        StoreOptions.Configure(options, Environment.GetEnvironmentVariable("GYM_LOCAL_MIGRATION"), true);
        return new(options.Options, new TenantGuard());
    }
}
