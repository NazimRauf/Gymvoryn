using Npgsql;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>
/// A conservative inventory of persisted, installation-defined database state. The preflight
/// does not read application rows; any user relation, custom schema/object, large object,
/// extension, or migration history makes the database existing and therefore backup-gated.
/// </summary>
public sealed record LocalDatabaseInventory(
    bool HasUserRelations,
    bool HasCustomSchemas,
    bool HasUserRoutines,
    bool HasUserTypes,
    bool HasLargeObjects,
    bool HasNonDefaultExtensions,
    bool HasMigrationHistory)
{
    public bool HasExistingState => HasUserRelations || HasCustomSchemas || HasUserRoutines ||
        HasUserTypes || HasLargeObjects || HasNonDefaultExtensions || HasMigrationHistory;
}

public enum LocalDatabaseClassification
{
    FreshEmpty,
    ExistingOrAmbiguous
}

public interface ILocalDatabaseInspector
{
    Task<LocalDatabaseInventory> InspectAsync(CancellationToken cancellationToken = default);
}

public interface ILocalInstallationOwnerResolver
{
    Task<Gymvoryn.Backup.Owner> ReadBoundInstallationOwnerAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// A failed or incomplete inspection throws and never becomes FreshEmpty. Only a completed
/// catalog inspection with no user state is eligible for the fresh-install path.
/// </summary>
public static class LocalDatabasePreflight
{
    public static async Task<LocalDatabaseClassification> ClassifyAsync(
        ILocalDatabaseInspector inspector, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inspector);
        cancellationToken.ThrowIfCancellationRequested();
        var inventory = await inspector.InspectAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Database inventory was unavailable; migration must remain blocked.");
        cancellationToken.ThrowIfCancellationRequested();
        return inventory.HasExistingState
            ? LocalDatabaseClassification.ExistingOrAmbiguous
            : LocalDatabaseClassification.FreshEmpty;
    }
}

/// <summary>Catalog-only inspector for an explicitly provisioned setup-role connection.</summary>
public sealed class NpgsqlLocalDatabaseInspector : ILocalDatabaseInspector, ILocalInstallationOwnerResolver
{
    private const string InventorySql = """
        WITH user_namespaces AS (
          SELECT oid, nspname FROM pg_catalog.pg_namespace
          WHERE nspname <> 'information_schema'
            AND nspname !~ '^pg_(catalog|toast(_temp_[0-9]+)?|temp_[0-9]+)$'
        )
        SELECT
          EXISTS (
            SELECT 1 FROM pg_catalog.pg_class c
            JOIN user_namespaces n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r','p','v','m','S','f')
          ) AS has_user_relations,
          EXISTS (
            SELECT 1 FROM user_namespaces n WHERE n.nspname <> 'public'
          ) AS has_custom_schemas,
          EXISTS (
            SELECT 1 FROM pg_catalog.pg_proc p
            JOIN user_namespaces n ON n.oid = p.pronamespace
          ) AS has_user_routines,
          EXISTS (
            SELECT 1 FROM pg_catalog.pg_type t
            JOIN user_namespaces n ON n.oid = t.typnamespace WHERE t.typrelid = 0
          ) AS has_user_types,
          EXISTS (SELECT 1 FROM pg_catalog.pg_largeobject_metadata LIMIT 1) AS has_large_objects,
          EXISTS (SELECT 1 FROM pg_catalog.pg_extension WHERE extname <> 'plpgsql') AS has_nondefault_extensions,
          EXISTS (
            SELECT 1 FROM pg_catalog.pg_class c
            JOIN user_namespaces n ON n.oid = c.relnamespace
            WHERE c.relname = '__EFMigrationsHistory'
          ) AS has_migration_history
        """;

    private readonly string _connectionString;

    public NpgsqlLocalDatabaseInspector(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("A protected local setup connection is required.", nameof(connectionString));

        var settings = new NpgsqlConnectionStringBuilder(connectionString);
        if (!string.Equals(settings.Username, "gym_local_setup", StringComparison.Ordinal))
            throw new InvalidOperationException("Database preflight requires the separate gym_local_setup credential.");
        if (settings.NoResetOnClose || settings.Multiplexing || settings.IncludeErrorDetail || settings.LogParameters)
            throw new InvalidOperationException("Unsafe database inspection connection options are rejected.");
        if (settings.Host is not ("localhost" or "127.0.0.1" or "::1") && settings.SslMode != SslMode.VerifyFull)
            throw new InvalidOperationException("Remote database inspection requires verified TLS.");

        _connectionString = settings.ConnectionString;
    }

    public async Task<LocalDatabaseInventory> InspectAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand(InventorySql, connection)
        {
            CommandTimeout = 10
        };
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false) || reader.FieldCount != 7)
            throw new InvalidOperationException("Database inventory query returned an incomplete result; migration must remain blocked.");

        return new LocalDatabaseInventory(
            reader.GetBoolean(0), reader.GetBoolean(1), reader.GetBoolean(2), reader.GetBoolean(3),
            reader.GetBoolean(4), reader.GetBoolean(5), reader.GetBoolean(6));
    }

    /// <summary>Resolves the already-activated local installation from the database's unique
    /// binding. It never accepts owner identifiers from caller configuration.</summary>
    public async Task<Gymvoryn.Backup.Owner> ReadBoundInstallationOwnerAsync(
        CancellationToken cancellationToken = default)
    {
        return await TryReadBoundInstallationOwnerAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("An existing database has no valid local installation binding; migration is blocked.");
    }

    public async Task<Gymvoryn.Backup.Owner?> TryReadBoundInstallationOwnerAsync(
        CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand("""
            SELECT b.tenant_id, i."BranchId", b.installation_id
              FROM public.local_binding b
              JOIN public."Installations" i ON i."Id"=b.installation_id AND i."TenantId"=b.tenant_id
             ORDER BY b.singleton
             LIMIT 2
            """, connection)
        {
            CommandTimeout = 10
        };
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
        var tenant = reader.GetGuid(0);
        var branch = reader.GetGuid(1);
        var installation = reader.GetGuid(2);
        if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("Multiple local installation bindings are ambiguous; migration is blocked.");
        var owner = new Gymvoryn.Backup.Owner(Gymvoryn.Backup.Boundary.Installation, tenant, branch, installation);
        if (!owner.Valid) throw new InvalidOperationException("Local installation binding is invalid; migration is blocked.");
        return owner;
    }

    public async Task<string> ReadSchemaVersionAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var exists = new NpgsqlCommand("SELECT to_regclass('public.\"__LocalHistory\"') IS NOT NULL", connection)
        {
            CommandTimeout = 10
        };
        if (await exists.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not true)
            return "unmigrated";
        await using var command = new NpgsqlCommand("SELECT \"MigrationId\" FROM public.\"__LocalHistory\" ORDER BY \"MigrationId\" DESC LIMIT 1", connection)
        {
            CommandTimeout = 10
        };
        var value = (string?)await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(value) || value.Length > 128)
            throw new InvalidOperationException("Local migration history is ambiguous; full backup is blocked.");
        return value;
    }
}
