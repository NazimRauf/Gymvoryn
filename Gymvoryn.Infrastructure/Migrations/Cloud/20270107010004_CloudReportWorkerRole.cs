using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Cloud;

[DbContext(typeof(CloudDbContext))]
[Migration("20270107010004_CloudReportWorkerRole")]
public sealed class CloudReportWorkerRole : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN
          IF NOT EXISTS(SELECT FROM pg_catalog.pg_roles WHERE rolname='gym_report_worker'
              AND rolcanlogin AND NOT rolsuper AND NOT rolbypassrls AND NOT rolcreaterole AND NOT rolcreatedb
              AND NOT rolinherit
              AND NOT EXISTS(SELECT FROM pg_catalog.pg_auth_members m
                WHERE m.roleid=(SELECT oid FROM pg_catalog.pg_roles WHERE rolname='gym_report_worker')
                   OR m.member=(SELECT oid FROM pg_catalog.pg_roles WHERE rolname='gym_report_worker'))) THEN
            RAISE EXCEPTION 'Pre-provision gym_report_worker as a non-inheriting, non-privileged login role with no memberships';
          END IF;
        END $$;

        ALTER POLICY tenant_scope ON public."Tenants" TO gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public."Branches" TO gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public."Accounts" TO gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public."BranchGrants" TO gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public."CustomRoles" TO gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public."SecurityEvents" TO gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public.saas_entries TO gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public.license_events TO gym_console,gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public.members TO gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public.device_activity TO gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public.member_finance TO gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public.report_preferences TO gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public.report_schedules TO gym_cloud,gym_report_worker;
        ALTER POLICY tenant_scope ON public.report_runs TO gym_cloud,gym_report_worker;

        GRANT USAGE ON SCHEMA public TO gym_report_worker;
        GRANT SELECT ("Id","Status","Details_Name","Details_TimeZoneId") ON public."Tenants" TO gym_report_worker;
        GRANT SELECT ("Id","TenantId","Status","Name") ON public."Branches" TO gym_report_worker;
        GRANT SELECT ("ScopeId","Id","Active","LockedUntil","Role","CustomId") ON public."Accounts" TO gym_report_worker;
        GRANT SELECT ("ScopeId","UserId","BranchId","Enabled") ON public."BranchGrants" TO gym_report_worker;
        GRANT SELECT ("ScopeId","Id","Grants") ON public."CustomRoles" TO gym_report_worker;
        GRANT INSERT ("ScopeId","Id","Actor","Subject","Correlation","Action","AtUtc")
            ON public."SecurityEvents" TO gym_report_worker;
        GRANT SELECT ON public.saas_entries,public.saas_plans,public.license_events TO gym_report_worker;
        GRANT SELECT (tenant,branch,id,registered,status) ON public.members TO gym_report_worker;
        GRANT SELECT (tenant,branch,operation,kind,actor,at_utc,day,installation,device,member,target,code,payload,revision)
            ON public.device_activity TO gym_report_worker;
        GRANT SELECT (tenant,branch,operation,revision,business_day,currency,data) ON public.member_finance TO gym_report_worker;
        GRANT SELECT ON public.report_preferences TO gym_report_worker;
        GRANT SELECT,UPDATE ON public.report_schedules TO gym_report_worker;
        GRANT SELECT,INSERT,UPDATE ON public.report_runs TO gym_report_worker;
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Keep the restricted report worker policy and grants; restore a reviewed backup to roll back.");
}
