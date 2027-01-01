using Npgsql;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>
/// Grants a separately authenticated, read-only local backup identity SELECT access to the
/// complete local database. Runtime tenant policies and grants are never changed. On forced-RLS
/// tables an additional SELECT-only policy applies solely to gym_backup_reader.
/// </summary>
public static class LocalBackupRlsAccessProvisioner
{
    private const string RoleSafetySql = """
        SELECT current_user = 'gym_backup_reader'
           AND NOT r.rolsuper AND NOT r.rolbypassrls AND NOT r.rolcreaterole
           AND NOT r.rolcreatedb AND NOT r.rolreplication
           AND NOT has_database_privilege(r.oid, current_database(), 'CREATE')
           AND NOT has_database_privilege(r.oid, current_database(), 'TEMP')
           AND NOT has_schema_privilege(r.oid, 'public', 'CREATE')
           AND NOT EXISTS (SELECT FROM pg_catalog.pg_auth_members m
                            WHERE m.member = r.oid OR m.roleid = r.oid)
           AND NOT EXISTS (
               SELECT FROM pg_catalog.pg_class c
               JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
               WHERE n.nspname = 'public' AND c.relkind IN ('r','p')
                 AND (has_table_privilege(r.oid,c.oid,'INSERT')
                   OR has_table_privilege(r.oid,c.oid,'UPDATE')
                   OR has_table_privilege(r.oid,c.oid,'DELETE')
                   OR has_table_privilege(r.oid,c.oid,'TRUNCATE')
                   OR has_table_privilege(r.oid,c.oid,'REFERENCES')
                   OR has_table_privilege(r.oid,c.oid,'TRIGGER')))
          FROM pg_catalog.pg_roles r
         WHERE r.rolname = 'gym_backup_reader'
        """;

    internal const string MigrationSql = """
        DO $gymvoryn_backup_access$
        DECLARE
            backup_oid oid;
            item record;
            existing_policy record;
        BEGIN
            SELECT oid INTO backup_oid FROM pg_catalog.pg_roles WHERE rolname='gym_backup_reader';
            IF backup_oid IS NULL OR EXISTS (
                SELECT FROM pg_catalog.pg_roles r
                 WHERE r.oid=backup_oid AND (NOT r.rolcanlogin OR r.rolsuper OR r.rolbypassrls OR r.rolcreaterole
                    OR r.rolcreatedb OR r.rolreplication
                    OR has_database_privilege(r.oid,current_database(),'CREATE')
                    OR has_database_privilege(r.oid,current_database(),'TEMP')
                    OR has_schema_privilege(r.oid,'public','CREATE'))
            ) OR EXISTS (SELECT FROM pg_catalog.pg_auth_members m
                          WHERE m.member=backup_oid OR m.roleid=backup_oid)
              OR EXISTS (
                SELECT FROM pg_catalog.pg_class c
                JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
                WHERE n.nspname='public' AND c.relkind IN ('r','p')
                  AND (has_table_privilege(backup_oid,c.oid,'INSERT')
                    OR has_table_privilege(backup_oid,c.oid,'UPDATE')
                    OR has_table_privilege(backup_oid,c.oid,'DELETE')
                    OR has_table_privilege(backup_oid,c.oid,'TRUNCATE')
                    OR has_table_privilege(backup_oid,c.oid,'REFERENCES')
                    OR has_table_privilege(backup_oid,c.oid,'TRIGGER'))
              ) THEN
                RAISE EXCEPTION 'restricted backup role required';
            END IF;

            EXECUTE 'GRANT USAGE ON SCHEMA public TO gym_backup_reader';
            FOR item IN
                SELECT c.oid,c.relname,c.relkind,c.relrowsecurity,c.relforcerowsecurity
                  FROM pg_catalog.pg_class c
                  JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
                 WHERE n.nspname='public' AND c.relkind IN ('r','p')
                 ORDER BY c.relname
            LOOP
                IF item.relrowsecurity AND NOT item.relforcerowsecurity THEN
                    RAISE EXCEPTION 'RLS is not forced on a local table';
                END IF;
                EXECUTE format('GRANT SELECT ON TABLE public.%I TO gym_backup_reader',item.relname);
                IF item.relrowsecurity THEN
                    SELECT p.polcmd,p.polpermissive,p.polroles,pg_catalog.pg_get_expr(p.polqual,p.polrelid) AS predicate
                      INTO existing_policy
                      FROM pg_catalog.pg_policy p
                     WHERE p.polrelid=item.oid AND p.polname='gym_backup_reader_full_read';
                    IF FOUND THEN
                        IF existing_policy.polcmd <> 'r' OR NOT existing_policy.polpermissive
                           OR existing_policy.polroles <> ARRAY[backup_oid]::oid[]
                           OR existing_policy.predicate NOT IN ('true','(true)') THEN
                            RAISE EXCEPTION 'conflicting backup reader policy';
                        END IF;
                    ELSE
                        EXECUTE format('CREATE POLICY gym_backup_reader_full_read ON public.%I FOR SELECT TO gym_backup_reader USING (true)',item.relname);
                    END IF;
                END IF;
            END LOOP;
            EXECUTE 'GRANT SELECT ON ALL SEQUENCES IN SCHEMA public TO gym_backup_reader';

            IF EXISTS (
                SELECT FROM pg_catalog.pg_largeobject_metadata m
                 WHERE m.lomowner <> backup_oid AND NOT EXISTS (
                    SELECT FROM pg_catalog.aclexplode(
                        coalesce(m.lomacl,pg_catalog.acldefault('L',m.lomowner))) a
                     WHERE a.grantee IN (backup_oid,0) AND a.privilege_type='SELECT')
            ) THEN
                RAISE EXCEPTION 'large object read coverage is incomplete';
            END IF;
        END
        $gymvoryn_backup_access$;
        """;

    /// <summary>
    /// Validates the actual backup connection, then applies idempotent grants and policies in a
    /// single setup-role transaction. This does not disable RLS or change the gym_local policy.
    /// </summary>
    public static async Task EnsureFullReadCoverageAsync(string localSetupConnection,
        string backupConnection, CancellationToken cancellationToken = default)
    {
        var setup = new NpgsqlConnectionStringBuilder(localSetupConnection);
        if (setup.Username != "gym_local_setup" || setup.NoResetOnClose || setup.Multiplexing ||
            setup.IncludeErrorDetail || setup.LogParameters ||
            setup.Host is not ("localhost" or "127.0.0.1" or "::1") && setup.SslMode != SslMode.VerifyFull)
            throw new InvalidOperationException("Backup access provisioning requires the protected local setup identity.");

        var backup = new NpgsqlConnectionStringBuilder(backupConnection);
        if (backup.Username != "gym_backup_reader" || string.IsNullOrWhiteSpace(backup.Password) ||
            backup.Host is not ("localhost" or "127.0.0.1" or "::1") || backup.SslMode != SslMode.VerifyFull ||
            backup.NoResetOnClose || backup.Multiplexing || backup.IncludeErrorDetail || backup.LogParameters ||
            !string.Equals(backup.Database, setup.Database, StringComparison.Ordinal) || backup.Port != setup.Port)
            throw new InvalidOperationException("Backup credentials must target the same local database with verified TLS.");

        await using (var connection = new NpgsqlConnection(backup.ConnectionString))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var check = new NpgsqlCommand(RoleSafetySql, connection) { CommandTimeout = 10 };
            if (await check.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not true)
                throw new InvalidOperationException("The backup identity is absent, privileged, shared through role membership, or writable.");
        }

        await using var setupConnection = new NpgsqlConnection(setup.ConnectionString);
        await setupConnection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await setupConnection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var command = new NpgsqlCommand(MigrationSql, setupConnection, transaction)
            { CommandTimeout = 30 };
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }
}
