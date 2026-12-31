using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Cloud;

[DbContext(typeof(CloudDbContext))]
[Migration("20270107010003_CloudScheduledReportExecution")]
public sealed class CloudScheduledReportExecution : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE public.report_runs DROP CONSTRAINT report_runs_state_check;
        UPDATE public.report_runs SET state='failed',failure_reason='legacy_artifact_unavailable'
          WHERE state='available';
        ALTER TABLE public.report_runs ADD CONSTRAINT report_runs_state_check
          CHECK(state IN ('running','retry_wait','completed','failed','expired'));
        ALTER TABLE public.report_schedules DROP CONSTRAINT report_schedules_last_status_check;
        ALTER TABLE public.report_schedules ADD CONSTRAINT report_schedules_last_status_check
          CHECK(last_status IN ('scheduled','running','retry-pending','retry-exhausted','completed','failed','cancelled'));

        ALTER TABLE public.report_runs
          ADD COLUMN schedule_version int NOT NULL DEFAULT 1 CHECK(schedule_version>0),
          ADD COLUMN attempts smallint NOT NULL DEFAULT 0 CHECK(attempts BETWEEN 0 AND 5),
          ADD COLUMN lease_token uuid,
          ADD COLUMN lease_until timestamptz,
          ADD COLUMN next_attempt_at timestamptz,
          ADD COLUMN generated_at timestamptz,
          ADD COLUMN file_size bigint,
          ADD COLUMN integrity_sha256 char(64),
          ADD COLUMN protected_content bytea,
          ADD COLUMN expires_at timestamptz,
          ADD COLUMN contains_financial_data boolean NOT NULL DEFAULT false,
          ADD COLUMN parameters jsonb NOT NULL DEFAULT '{}'::jsonb CHECK(jsonb_typeof(parameters)='object');

        ALTER TABLE public.report_runs ADD CONSTRAINT report_runs_lease_check
          CHECK((state='running' AND lease_token IS NOT NULL AND lease_until IS NOT NULL) OR
                (state<>'running' AND lease_token IS NULL AND lease_until IS NULL));
        ALTER TABLE public.report_runs ADD CONSTRAINT report_runs_retry_check
          CHECK((state='retry_wait')=(next_attempt_at IS NOT NULL));
        ALTER TABLE public.report_runs ADD CONSTRAINT report_runs_artifact_check
          CHECK((state IN ('completed','expired') AND generated_at IS NOT NULL AND file_size IS NOT NULL AND file_size>0 AND
                 integrity_sha256 IS NOT NULL AND integrity_sha256 ~ '^[A-F0-9]{64}$' AND expires_at IS NOT NULL AND
                 ((state='completed' AND protected_content IS NOT NULL) OR
                  (state='expired' AND protected_content IS NULL))) OR
                (state IN ('running','retry_wait','failed') AND generated_at IS NULL AND
                 file_size IS NULL AND integrity_sha256 IS NULL AND protected_content IS NULL AND expires_at IS NULL));
        CREATE INDEX report_runs_retry_due ON public.report_runs(next_attempt_at)
          WHERE state='retry_wait';
        CREATE INDEX report_runs_lease_due ON public.report_runs(lease_until)
          WHERE state='running';
        CREATE INDEX report_runs_expiry_due ON public.report_runs(expires_at)
          WHERE state='completed';
        CREATE INDEX report_runs_report_owner ON public.report_runs(tenant,report_id,account,created_at DESC,id);

        REVOKE ALL ON public.report_runs FROM PUBLIC,gym_cloud,gym_console,gym_platform;
        GRANT SELECT,INSERT,UPDATE ON public.report_runs TO gym_cloud;
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Preserve generated report history and execution state.");
}
