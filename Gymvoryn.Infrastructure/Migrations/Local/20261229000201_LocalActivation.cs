using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Local;

[DbContext(typeof(LocalDbContext))]
[Migration("20261229000201_LocalActivation")]
public sealed class LocalActivation : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE public.local_binding ADD COLUMN key_name text, ADD COLUMN public_key text,
            ADD COLUMN preferences jsonb;
        GRANT UPDATE (key_name,public_key) ON public.local_binding TO gym_local_setup;
        GRANT SELECT,INSERT ON public."Branches" TO gym_local_setup;
        CREATE POLICY setup_branch ON public."Branches" TO gym_local_setup
            USING (EXISTS (SELECT FROM public.local_binding WHERE tenant_id="TenantId"))
            WITH CHECK (EXISTS (SELECT FROM public.local_binding WHERE tenant_id="TenantId"));
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Restore a consistent backup or apply a forward migration.");
}
