using Gymvoryn.Application.Security;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Gymvoryn.Infrastructure.Identity;

// A lookup scope never sets ITenantContext. Only the authentication handler does that.
internal sealed class IdentityStore(StoreSettings settings)
{
    internal bool Local => settings.Local;

    internal async Task<T> Run<T>(Guid scope, Guid correlation, Func<IdentityWork, Task<T>> action,
        CancellationToken ct, bool provisioning = false, bool bindEmpty = false)
    {
        var platform = scope == Guid.Empty;
        if (Local && platform) throw new AuthDenied();
        var connection = platform ? settings.ConsoleConnection : settings.Connection;
        var expected = platform ? "gym_console" : Local ? provisioning ? "gym_local_setup" : "gym_local" : "gym_cloud";
        return await RunCore(scope, correlation, action, ct, connection, expected, provisioning, bindEmpty);
    }

    internal Task<T> RunReportWorker<T>(Guid tenant, Guid correlation, Func<IdentityWork, Task<T>> action,
        CancellationToken ct)
    {
        if (Local || tenant == Guid.Empty) throw new AuthDenied();
        return RunCore(tenant, correlation, action, ct, settings.ReportWorkerConnection, "gym_report_worker");
    }

    private async Task<T> RunCore<T>(Guid scope, Guid correlation, Func<IdentityWork, Task<T>> action,
        CancellationToken ct, string? connection, string expected, bool provisioning = false, bool bindEmpty = false)
    {
        var platform = scope == Guid.Empty;
        if (string.IsNullOrWhiteSpace(connection) || new NpgsqlConnectionStringBuilder(connection).Username != expected)
            throw new AuthDenied();

        await using GymContext db = Create(connection);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Database.SqlQuery<bool>($"""
            SELECT current_user = {expected} AND session_user = current_user
            AND NOT rolsuper AND NOT rolbypassrls AND NOT rolcreaterole AND NOT rolcreatedb
            AND NOT EXISTS (SELECT FROM pg_catalog.pg_auth_members WHERE member = r.oid)
            AND NOT EXISTS (SELECT FROM pg_catalog.pg_class c WHERE c.relowner = r.oid
                AND c.relnamespace = 'public'::regnamespace)
            AS "Value" FROM pg_catalog.pg_roles r WHERE rolname = current_user
            """).SingleAsync(ct)) throw new AuthDenied();

        if (!platform)
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('gym.tenant_id', {scope.ToString()}, true)", ct);
        if (bindEmpty)
        {
            if (!Local || !provisioning || scope == Guid.Empty) throw new AccessDenied();
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(59203371)", ct);
            if (await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT FROM public.local_binding WHERE tenant_id<>{scope}) AS "Value"
                """).SingleAsync(ct)) throw new InstallationError("binding-conflict");
        }
        if (Local && !bindEmpty && !await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT FROM public.local_binding WHERE tenant_id={scope}) AS "Value"
            """).SingleAsync(ct)) throw new AuthDenied();
        var work = new IdentityWork(db, scope, correlation, ct);
        T result;
        try
        {
            result = await action(work);
        }
        catch (Exception ex) when (ex is AccessDenied or AuthDenied)
        {
            db.ChangeTracker.Clear();
            work.Record(ex is AuthDenied ? "authentication.denied" : "access.denied", work.Actor);
            await db.SaveIdentityAsync(scope, ct);
            await tx.CommitAsync(ct);
            throw;
        }
        await db.SaveIdentityAsync(scope, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private GymContext Create(string connection)
    {
        if (Local)
        {
            var options = new DbContextOptionsBuilder<LocalDbContext>();
            StoreOptions.Configure(options, connection, true);
            return new LocalDbContext(options.Options, new TenantGuard());
        }
        var cloud = new DbContextOptionsBuilder<CloudDbContext>();
        StoreOptions.Configure(cloud, connection, false);
        return new CloudDbContext(cloud.Options, new TenantGuard());
    }
}

internal sealed class IdentityWork(GymContext db, Guid scope, Guid correlation, CancellationToken ct)
{
    internal GymContext Db => db;
    internal Guid Scope => scope;
    internal bool Platform => scope == Guid.Empty;
    internal Guid? Actor { get; set; }
    internal CancellationToken Ct => ct;
    internal IQueryable<Account> Accounts => db.Set<Account>().Where(a => a.ScopeId == Scope);
    internal IQueryable<CustomRole> Roles => db.Set<CustomRole>().Where(r => r.ScopeId == Scope);

    internal void Record(string action, Guid? subject = null) => db.Add(new SecurityEvent
    {
        ScopeId = Scope,
        Action = action,
        Subject = subject,
        Actor = Actor,
        Correlation = correlation,
        AtUtc = DateTimeOffset.UtcNow
    });

    internal async Task<bool> ActiveTenant() => Platform || await db.Database.SqlQuery<bool>($"""
        SELECT EXISTS (SELECT FROM public."Tenants" WHERE "Id"={Scope} AND "Status"=1) AS "Value"
        """).SingleAsync(ct);

    internal Task<Guid[]> Branches() => db.Database.SqlQuery<Guid>($"""
        SELECT "Id" AS "Value" FROM public."Branches" WHERE "TenantId"={Scope} AND "Status"=1
        """).ToArrayAsync(ct);
}
