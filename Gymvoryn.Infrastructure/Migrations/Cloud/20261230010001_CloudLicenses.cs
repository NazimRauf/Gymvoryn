using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Cloud;

[DbContext(typeof(CloudDbContext))]
[Migration("20261230010001_CloudLicenses")]
public sealed class CloudLicenses : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE public.installation_challenges DROP CONSTRAINT installation_challenges_purpose_check,
         ADD CONSTRAINT installation_challenges_purpose_check CHECK(purpose IN ('activate','snapshot','health','sync','license'));
        CREATE TABLE public.license_events(
         tenant uuid NOT NULL REFERENCES public."Tenants"("Id"), serial bigint NOT NULL,
         installation uuid, action text NOT NULL CHECK(action IN ('policy','approve','issue','revoke')),
         actor uuid NOT NULL, created timestamptz NOT NULL, data jsonb NOT NULL,
         PRIMARY KEY(tenant,serial), FOREIGN KEY(tenant,installation) REFERENCES public."Installations"("TenantId","Id"));
        ALTER TABLE public.license_events ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.license_events FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.license_events TO gym_console,gym_cloud
         USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid)
         WITH CHECK (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid);
        GRANT SELECT,INSERT ON public.license_events TO gym_console;
        GRANT SELECT ON public.license_events TO gym_cloud;
        """);
    protected override void Down(MigrationBuilder migration) => throw new NotSupportedException("Preserve license history.");
}
