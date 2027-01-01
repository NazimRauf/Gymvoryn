using Gymvoryn.Application.Interfaces;
using Gymvoryn.Application.Security;
using Gymvoryn.Domain.Organizations;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Gymvoryn.Tests.Database;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (!PostgresFixture.Enabled)
            Skip = "Requires isolated PostgreSQL databases and GYM_TEST_POSTGRES=1.";
    }
}

public sealed class PostgresFixture : IAsyncLifetime
{
    public static bool Enabled => Environment.GetEnvironmentVariable("GYM_TEST_POSTGRES") == "1";
    private sealed record Scope(Guid? TenantId) : ITenantContext;

    internal readonly Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider ConsoleKeys = new();
    internal readonly ManualTime ConsoleTime = new();
    internal Enrolled? ConsoleRoot { get; set; }

    public Tenant A { get; } = NewTenant();
    public Tenant B { get; } = NewTenant();
    public Guid Origin { get; } = Guid.NewGuid();
    public Guid OtherOrigin { get; } = Guid.NewGuid();
    public Guid LocalOrigin { get; } = Guid.NewGuid();
    public static Tenant NewTenant() => new(Guid.NewGuid().ToString("N"), new GymDetails("Gym", "test@example.org"));

    public static string Connection(bool local, string purpose = "RUNTIME")
    {
        var prefix = local ? "LOCAL" : "CLOUD";
        var key = $"GYM_TEST_{prefix}_{purpose}";
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(key)
            ?? throw new InvalidOperationException($"Missing {key}."));
        var expected = purpose switch
        {
            "MIGRATOR" => "gym_migrator",
            "REGISTRY" => local ? "gym_local_setup" : "gym_platform",
            "REPORT_WORKER" when !local => "gym_report_worker",
            "BACKUP" when local => "gym_backup_reader",
            _ => local ? "gym_local" : "gym_cloud"
        };
        if (settings.Host != "127.0.0.1" || settings.Username != expected ||
            settings.Database != $"gymvoryn_{prefix.ToLowerInvariant()}_test")
            throw new InvalidOperationException("Dedicated loopback test databases required.");
        settings.MaxPoolSize = 1;
        return settings.ConnectionString;
    }

    public static GymContext Create(Guid tenant, bool local = false, string purpose = "RUNTIME")
    {
        var guard = new TenantGuard(new Scope(tenant));
        if (local)
        {
            var options = new DbContextOptionsBuilder<LocalDbContext>();
            StoreOptions.Configure(options, Connection(true, purpose), true);
            return new LocalDbContext(options.Options, guard);
        }
        var cloud = new DbContextOptionsBuilder<CloudDbContext>();
        StoreOptions.Configure(cloud, Connection(false, purpose), false);
        return new CloudDbContext(cloud.Options, guard);
    }

    public static async Task<int> Sql(string connection, string statement, params object[] values)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var cmd = new NpgsqlCommand(statement, db);
        foreach (var value in values) cmd.Parameters.AddWithValue(value);
        return await cmd.ExecuteNonQueryAsync();
    }

    public async Task InitializeAsync()
    {
        if (!Enabled) return;
        await AssertReportWorkerRoleProvisioned();
        await AssertLocalBackupReaderRoleProvisioned();
        foreach (var local in new[] { false, true })
        {
            await using var db = Create(A.Id, local, "MIGRATOR");
            await db.Database.OpenConnectionAsync();
            if (await db.Database.SqlQueryRaw<bool>("""
                SELECT EXISTS (SELECT FROM pg_catalog.pg_tables WHERE schemaname = 'public') AS "Value"
                """).SingleAsync())
                throw new InvalidOperationException("An empty isolated database is required for each run.");
            await db.Database.CloseConnectionAsync();
            await db.Database.MigrateAsync();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        }
        await Seed(A, false, Origin);
        await Seed(B, false, OtherOrigin);
        await Seed(A, true, LocalOrigin);
    }

    public static async Task Seed(Tenant tenant, bool local, Guid installation)
    {
        var registry = Connection(local, "REGISTRY");
        if (local)
        {
            await Sql(registry, "INSERT INTO public.local_binding(tenant_id,installation_id) VALUES ($1,$2)",
                tenant.Id, installation);
            await Sql(registry, """
                INSERT INTO "Tenants" ("Id","Code","Status","Details_Name","Details_ContactEmail",
                    "Details_Currency","Details_TimeZoneId","CreatedAtUtc","Version")
                VALUES ($1,$2,1,'Gym','test@example.org','PKR','Asia/Karachi',now(),1)
                """, tenant.Id, tenant.Code);
        }
        else
        {
            await using var source = NpgsqlDataSource.Create(registry);
            Assert.True(await new PlatformRegistry(source).TryRegisterAsync(tenant, default));
        }
        await using var db = Create(tenant.Id, local);
        var branch = await AddBranch(db, "MAIN");
        await Sql(registry, """
            INSERT INTO "Installations" ("Id","TenantId","BranchId","Name","Status","Version","CreatedAtUtc")
            VALUES ($1,$2,$3,'Test',1,1,now())
            """, installation, tenant.Id, branch.Id);
    }

    public static async Task<Branch> AddBranch(GymContext db, string? code = null)
    {
        Branch? result = null;
        await db.ExecuteAsync(async ct =>
        {
            var tenant = await db.Tenants.SingleAsync(ct);
            result = tenant.OpenBranch("Branch", "Address", code);
            db.Branches.Add(result);
            await ((IUnitOfWork)db).SaveChangesAsync(ct);
        });
        return result!;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task AssertReportWorkerRoleProvisioned()
    {
        var connection = Connection(false,"REPORT_WORKER");
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT current_user='gym_report_worker' AND current_database()='gymvoryn_cloud_test'
                AND NOT r.rolsuper AND NOT r.rolbypassrls AND NOT r.rolcreaterole AND NOT r.rolcreatedb
                AND NOT r.rolinherit AND NOT EXISTS(SELECT FROM pg_catalog.pg_auth_members m
                    WHERE m.roleid=r.oid OR m.member=r.oid)
            FROM pg_catalog.pg_roles r WHERE r.rolname=current_user
            """,db);
        if(await command.ExecuteScalarAsync() is not true)
            throw new InvalidOperationException("The dedicated report-worker test login is not least-privileged.");
    }

    private static async Task AssertLocalBackupReaderRoleProvisioned()
    {
        var connection = Connection(true, "BACKUP");
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT current_user='gym_backup_reader' AND current_database()='gymvoryn_local_test'
                AND NOT r.rolsuper AND NOT r.rolbypassrls AND NOT r.rolcreaterole AND NOT r.rolcreatedb
                AND NOT r.rolreplication AND NOT has_database_privilege(r.oid,current_database(),'CREATE')
                AND NOT has_database_privilege(r.oid,current_database(),'TEMP')
                AND NOT EXISTS(SELECT FROM pg_catalog.pg_auth_members m WHERE m.roleid=r.oid OR m.member=r.oid)
            FROM pg_catalog.pg_roles r WHERE r.rolname=current_user
            """, db);
        if (await command.ExecuteScalarAsync() is not true)
            throw new InvalidOperationException("The dedicated local backup reader login is not least-privileged.");
    }
}
