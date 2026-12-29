using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Local;

[DbContext(typeof(LocalDbContext))]
[Migration("20270103010002_LocalBranchFinance")]
public sealed class LocalBranchFinance : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        DO $$
        DECLARE rule record;
        BEGIN
          FOR rule IN SELECT conname,pg_get_constraintdef(oid) AS def FROM pg_constraint
            WHERE conrelid='public.member_finance'::regclass AND contype='c' AND pg_get_constraintdef(oid) LIKE '%action%'
          LOOP
            EXECUTE format('ALTER TABLE public.member_finance DROP CONSTRAINT %I',rule.conname);

          END LOOP;
        END $$;
        ALTER TABLE public.member_finance ALTER COLUMN member DROP NOT NULL,
          ADD FOREIGN KEY(tenant,branch) REFERENCES public."Branches"("TenantId","Id"),
          ADD CONSTRAINT finance_payload CHECK (
            data->'command'->>'action' IS NOT NULL AND (data->>'tenant')::uuid IS NOT DISTINCT FROM tenant
            AND (data->>'version')::integer IS NOT DISTINCT FROM version
            AND (data->>'day')::date IS NOT DISTINCT FROM business_day
            AND (data->>'period')::uuid IS NOT DISTINCT FROM period
            AND (data->'command'->>'source')::uuid IS NOT DISTINCT FROM source
            AND (data->'command'->>'reference') IS NOT DISTINCT FROM reference
            AND (data->'command'->>'branch')::uuid IS NOT DISTINCT FROM branch
            AND (data->'command'->>'operation')::uuid IS NOT DISTINCT FROM operation
            AND (data->'command'->>'member')::uuid IS NOT DISTINCT FROM COALESCE(member,'00000000-0000-0000-0000-000000000000'::uuid)
            AND data->'command'->>'currency' IS NOT DISTINCT FROM currency),
          ADD CONSTRAINT finance_scope CHECK (
           (member IS NOT NULL AND data->'command'->>'action' IN ('invoice','payment','verify','verifyAdvance','reject','allocate','refund','reverse','credit') AND NOT (data ? 'entry')) OR
           (member IS NULL AND period IS NULL AND source IS NULL AND data->'command'->>'action'='branch'
           AND data->'entry'->>'action' IS NOT NULL
           AND data->'entry'->>'action' IN ('account','category','disable','register','opening','draft','submit','approve','reject','post','direct','income','transfer','reverse','open','close','resolve','dispute','lock','unlock','schedule','generate','policy')) );
        CREATE UNIQUE INDEX branch_finance_version ON public.member_finance(tenant,branch,version) WHERE member IS NULL;
        CREATE UNIQUE INDEX branch_finance_code ON public.member_finance(tenant,branch,(data->'entry'->>'code'))
          WHERE data->'entry'->>'action' IN ('account','category','register','schedule');
        CREATE UNIQUE INDEX branch_close_once ON public.member_finance(tenant,branch,(data->'entry'->>'target'))
          WHERE data->'entry'->>'action'='close';
        CREATE UNIQUE INDEX branch_open_once ON public.member_finance(tenant,branch,(data->'entry'->>'account'),(coalesce(data->'entry'->>'target','initial'))) WHERE data->'entry'->>'action'='open';
        CREATE UNIQUE INDEX branch_schedule_once ON public.member_finance(tenant,branch,(data->'entry'->>'target'),(data->'entry'->>'date')) WHERE data->'entry'->>'action'='generate';
        CREATE UNIQUE INDEX branch_resolve_once ON public.member_finance(tenant,branch,(data->'entry'->>'target')) WHERE data->'entry'->>'action'='resolve';
        CREATE INDEX branch_actions ON public.member_finance(tenant,branch,(data->'entry'->>'action'),business_day);
        """);
    protected override void Down(MigrationBuilder migration) => throw new NotSupportedException("Preserve journal history.");
}
