using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Cloud;

[DbContext(typeof(CloudDbContext))]
[Migration("20270107010001_CloudSavedReports")]
public sealed class CloudSavedReports : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE public.report_preferences(
            tenant uuid NOT NULL,
            id uuid NOT NULL,
            account uuid NOT NULL,
            name varchar(80) NOT NULL CHECK(length(btrim(name)) BETWEEN 1 AND 80),
            report_type text NOT NULL CHECK(report_type IN ('business')),
            branch_ids uuid[] NOT NULL CHECK(cardinality(branch_ids) BETWEEN 1 AND 32),
            date_range text NOT NULL CHECK(date_range IN ('today','yesterday','this-week','last-week',
                'this-month','last-month','this-quarter','this-year','last-year','last-30-days','custom')),
            from_day date,
            to_day date,
            comparison text NOT NULL CHECK(comparison IN ('none','previous-equivalent','previous-month','previous-year')),
            currency char(3) NOT NULL CHECK(currency ~ '^[A-Z]{3}$'),
            output_format text NOT NULL CHECK(output_format IN ('csv','xlsx')),
            parameters jsonb NOT NULL DEFAULT '{}'::jsonb CHECK(jsonb_typeof(parameters)='object' AND pg_column_size(parameters)<=16384),
            version int NOT NULL DEFAULT 1 CHECK(version>0),
            deleted_at timestamptz,
            created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY(tenant,id),
            UNIQUE(tenant,id,account),
            FOREIGN KEY(tenant,account) REFERENCES public."Accounts"("ScopeId","Id") ON DELETE RESTRICT,
            CHECK((date_range='custom' AND from_day IS NOT NULL AND to_day IS NOT NULL AND from_day<=to_day
                AND to_day-from_day<366) OR (date_range<>'custom' AND from_day IS NULL AND to_day IS NULL))
        );
        CREATE UNIQUE INDEX report_preferences_name ON public.report_preferences(tenant,account,name) WHERE deleted_at IS NULL;
        CREATE INDEX report_preferences_owner ON public.report_preferences(tenant,account,updated_at DESC);
        CREATE TABLE public.report_schedules(
            tenant uuid NOT NULL,
            id uuid NOT NULL,
            report_id uuid NOT NULL,
            account uuid NOT NULL,
            cadence text NOT NULL CHECK(cadence IN ('daily','weekly','monthly')),
            local_time time NOT NULL,
            timezone text NOT NULL CHECK(length(timezone) BETWEEN 1 AND 80),
            iso_weekday smallint,
            month_day smallint,
            enabled boolean NOT NULL DEFAULT false,
            next_at timestamptz,
            last_at timestamptz,
            last_status text NOT NULL DEFAULT 'scheduled' CHECK(last_status IN ('scheduled','completed','failed','cancelled')),
            failure_reason varchar(160),
            attempts smallint NOT NULL DEFAULT 0 CHECK(attempts BETWEEN 0 AND 5),
            max_attempts smallint NOT NULL DEFAULT 3 CHECK(max_attempts BETWEEN 1 AND 5),
            retry_minutes smallint NOT NULL DEFAULT 5 CHECK(retry_minutes BETWEEN 1 AND 60),
            version int NOT NULL DEFAULT 1 CHECK(version>0),
            created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            deleted_at timestamptz,
            PRIMARY KEY(tenant,id),
            UNIQUE(tenant,id,report_id,account),
            FOREIGN KEY(tenant,report_id,account) REFERENCES public.report_preferences(tenant,id,account) ON DELETE RESTRICT,
            CHECK((cadence='daily' AND iso_weekday IS NULL AND month_day IS NULL) OR
                  (cadence='weekly' AND iso_weekday BETWEEN 1 AND 7 AND month_day IS NULL) OR
                  (cadence='monthly' AND iso_weekday IS NULL AND month_day BETWEEN 1 AND 31)),
            CHECK(enabled=(next_at IS NOT NULL)),
            CHECK(deleted_at IS NULL OR NOT enabled)
        );
        CREATE UNIQUE INDEX report_schedule_report ON public.report_schedules(tenant,report_id) WHERE deleted_at IS NULL;
        CREATE INDEX report_schedule_due ON public.report_schedules(next_at) WHERE enabled AND deleted_at IS NULL;
        CREATE TABLE public.report_runs(
            tenant uuid NOT NULL,
            id uuid NOT NULL,
            schedule_id uuid NOT NULL,
            report_id uuid NOT NULL,
            account uuid NOT NULL,
            branch uuid NOT NULL,
            due_at timestamptz NOT NULL,
            state text NOT NULL CHECK(state IN ('available','failed')),
            from_day date NOT NULL,
            to_day date NOT NULL CHECK(from_day<=to_day AND to_day-from_day<366),
            currency char(3) NOT NULL CHECK(currency ~ '^[A-Z]{3}$'),
            output_format text NOT NULL CHECK(output_format IN ('csv','xlsx')),
            failure_reason varchar(160),
            created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY(tenant,id),
            UNIQUE(tenant,schedule_id,due_at),
            FOREIGN KEY(tenant,schedule_id,report_id,account)
                REFERENCES public.report_schedules(tenant,id,report_id,account) ON DELETE RESTRICT,
            FOREIGN KEY(tenant,report_id,account)
                REFERENCES public.report_preferences(tenant,id,account) ON DELETE RESTRICT,
            FOREIGN KEY(tenant,account) REFERENCES public."Accounts"("ScopeId","Id") ON DELETE RESTRICT,
            FOREIGN KEY(tenant,branch) REFERENCES public."Branches"("TenantId","Id") ON DELETE RESTRICT
        );
        CREATE INDEX report_runs_owner ON public.report_runs(tenant,account,created_at DESC);
        ALTER TABLE public.report_schedules ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.report_schedules FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.report_schedules TO gym_cloud
          USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid)
          WITH CHECK (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid);
        ALTER TABLE public.report_runs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.report_runs FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.report_runs TO gym_cloud
          USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid)
          WITH CHECK (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid);
        ALTER TABLE public.report_preferences ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.report_preferences FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.report_preferences TO gym_cloud
          USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid)
          WITH CHECK (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid);
        REVOKE ALL ON public.report_preferences,public.report_schedules,public.report_runs FROM PUBLIC,gym_cloud,gym_console,gym_platform;
        GRANT SELECT,INSERT,UPDATE ON public.report_preferences TO gym_cloud;
        GRANT SELECT,INSERT,UPDATE ON public.report_schedules TO gym_cloud;
        GRANT SELECT,INSERT ON public.report_runs TO gym_cloud;
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Preserve saved report preference history.");
}
