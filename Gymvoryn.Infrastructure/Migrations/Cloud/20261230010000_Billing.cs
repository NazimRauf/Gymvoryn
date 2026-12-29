using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Cloud;

[DbContext(typeof(CloudDbContext))]
[Migration("20261230010000_Billing")]
public sealed class BillingMigration : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE public.saas_plans (
            code text NOT NULL, version integer NOT NULL CHECK(version>0),
            actor uuid NOT NULL, created timestamptz NOT NULL DEFAULT now(), terms jsonb NOT NULL,
            PRIMARY KEY(code,version));
        CREATE TABLE public.saas_entries (
            tenant uuid NOT NULL REFERENCES public."Tenants"("Id") ON DELETE RESTRICT,
            revision integer NOT NULL CHECK(revision>0), operation uuid NOT NULL UNIQUE,
            event jsonb NOT NULL, period_start date, reference text, code text, plan_version integer,
            invoice uuid, payment uuid,
            PRIMARY KEY(tenant,revision), UNIQUE(tenant,operation), UNIQUE(tenant,period_start),
            UNIQUE(tenant,reference),
            FOREIGN KEY(code,plan_version) REFERENCES public.saas_plans(code,version),
            FOREIGN KEY(tenant,invoice) REFERENCES public.saas_entries(tenant,operation),
            FOREIGN KEY(tenant,payment) REFERENCES public.saas_entries(tenant,operation));
        ALTER TABLE public.saas_entries ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.saas_entries FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.saas_entries FOR SELECT TO gym_cloud
            USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid);
        CREATE POLICY commercial_read ON public.saas_entries FOR SELECT TO gym_console USING (true);
        CREATE POLICY commercial_write ON public.saas_entries FOR INSERT TO gym_console
            WITH CHECK (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid);
        GRANT SELECT,INSERT ON public.saas_entries,public.saas_plans TO gym_console;
        GRANT SELECT ON public.saas_entries TO gym_cloud;
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Preserve issued agreements and posted financial history.");
}
