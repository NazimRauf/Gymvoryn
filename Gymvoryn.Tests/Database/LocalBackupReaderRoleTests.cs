using Npgsql;

namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests
{
    [PostgresFact]
    public async Task LocalBackupReaderCanReadCompleteForcedRlsDatabaseWithoutChangingRuntimeIsolation()
    {
        await using (var backup = new NpgsqlConnection(PostgresFixture.Connection(true, "BACKUP")))
        {
            await backup.OpenAsync();
            await using var inventory = new NpgsqlCommand("""
                SELECT c.relname,c.relrowsecurity,c.relforcerowsecurity,
                       has_table_privilege(current_user,c.oid,'SELECT'),
                       has_table_privilege(current_user,c.oid,'INSERT'),
                       has_table_privilege(current_user,c.oid,'UPDATE'),
                       has_table_privilege(current_user,c.oid,'DELETE')
                  FROM pg_catalog.pg_class c
                  JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
                 WHERE n.nspname='public' AND c.relkind IN ('r','p')
                 ORDER BY c.relname
                """, backup);
            await using var rows = await inventory.ExecuteReaderAsync();
            var relationCount = 0;
            var tableNames = new List<string>();
            while (await rows.ReadAsync())
            {
                relationCount++;
                var name = rows.GetString(0);
                Assert.True(rows.GetBoolean(3), $"Backup identity lacks SELECT on {name}.");
                Assert.False(rows.GetBoolean(4), $"Backup identity can INSERT into {name}.");
                Assert.False(rows.GetBoolean(5), $"Backup identity can UPDATE {name}.");
                Assert.False(rows.GetBoolean(6), $"Backup identity can DELETE from {name}.");
                Assert.False(rows.GetBoolean(1) && !rows.GetBoolean(2), $"RLS is not forced on {name}.");
                tableNames.Add(name);
            }
            Assert.True(relationCount > 20);
            await rows.DisposeAsync();
            foreach (var name in tableNames)
            {
                var quoted = "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
                await using var check = new NpgsqlCommand($"SELECT count(*) FROM public.{quoted}", backup)
                { CommandTimeout = 5 };
                _ = await check.ExecuteScalarAsync();
            }
        }

        await using var runtime = new NpgsqlConnection(PostgresFixture.Connection(true));
        await runtime.OpenAsync();
        await using (var unscoped = new NpgsqlCommand("SELECT count(*) FROM public.\"Tenants\"", runtime))
            Assert.Equal(0L, (long)(await unscoped.ExecuteScalarAsync())!);

        await using var transaction = await runtime.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand("SELECT set_config('gym.tenant_id',$1,true)", runtime, transaction))
        {
            scope.Parameters.AddWithValue(fixture.A.Id.ToString());
            _ = await scope.ExecuteScalarAsync();
        }
        await using (var scoped = new NpgsqlCommand("SELECT count(*) FROM public.\"Tenants\"", runtime, transaction))
            Assert.Equal(1L, (long)(await scoped.ExecuteScalarAsync())!);
    }
}
