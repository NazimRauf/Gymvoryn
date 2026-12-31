using Npgsql;

namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests
{
    [PostgresFact]
    public async Task ReportWorkerUsesNarrowGrantsAndForcedTenantRls()
    {
        await using var connection=new NpgsqlConnection(PostgresFixture.Connection(false,"REPORT_WORKER"));
        await connection.OpenAsync();

        await using(var grants=new NpgsqlCommand("""
            SELECT current_user='gym_report_worker'
              AND has_table_privilege(current_user,'public.report_runs','SELECT')
              AND has_table_privilege(current_user,'public.report_runs','INSERT')
              AND has_table_privilege(current_user,'public.report_schedules','UPDATE')
              AND has_column_privilege(current_user,'public."Accounts"','Id','SELECT')
              AND NOT has_column_privilege(current_user,'public."Accounts"','PasswordHash','SELECT')
              AND NOT has_table_privilege(current_user,'public.members','INSERT')
              AND (SELECT relrowsecurity AND relforcerowsecurity FROM pg_catalog.pg_class
                   WHERE oid='public.report_runs'::regclass)
              AND (SELECT relrowsecurity AND relforcerowsecurity FROM pg_catalog.pg_class
                   WHERE oid='public.report_schedules'::regclass)
            """,connection))
        {
            Assert.True(await grants.ExecuteScalarAsync() is true);
        }

        await using(var scope=new NpgsqlCommand("SELECT set_config('gym.tenant_id',$1,false)",connection))
        {
            scope.Parameters.AddWithValue(A.ToString());
            await scope.ExecuteScalarAsync();
        }
        await using(var visible=new NpgsqlCommand("SELECT count(*) FROM public.\"Tenants\" WHERE \"Id\"=$1",connection))
        {
            visible.Parameters.AddWithValue(A);
            Assert.Equal(1L,await visible.ExecuteScalarAsync());
        }
        await using(var replaceScope=new NpgsqlCommand("SELECT set_config('gym.tenant_id',$1,false)",connection))
        {
            replaceScope.Parameters.AddWithValue(B.ToString());
            await replaceScope.ExecuteScalarAsync();
        }
        await using(var hidden=new NpgsqlCommand("SELECT count(*) FROM public.\"Tenants\" WHERE \"Id\"=$1",connection))
        {
            hidden.Parameters.AddWithValue(A);
            Assert.Equal(0L,await hidden.ExecuteScalarAsync());
        }
    }
}
