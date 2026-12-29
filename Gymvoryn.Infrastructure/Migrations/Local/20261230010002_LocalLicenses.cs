using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Local;

[DbContext(typeof(LocalDbContext))]
[Migration("20261230010002_LocalLicenses")]
public sealed class LocalLicenses : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE public.license_cache(
         tenant uuid NOT NULL, installation uuid NOT NULL, protected_state text NOT NULL,
         PRIMARY KEY(tenant,installation), FOREIGN KEY(tenant,installation) REFERENCES public."Installations"("TenantId","Id"));
        ALTER TABLE public.license_cache ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.license_cache FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.license_cache TO gym_local
         USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid AND tenant=(SELECT tenant_id FROM public.local_binding) AND installation=(SELECT installation_id FROM public.local_binding));
        GRANT SELECT,INSERT,UPDATE(protected_state) ON public.license_cache TO gym_local;
        """);
    protected override void Down(MigrationBuilder migration) => throw new NotSupportedException("Preserve license history.");
}
