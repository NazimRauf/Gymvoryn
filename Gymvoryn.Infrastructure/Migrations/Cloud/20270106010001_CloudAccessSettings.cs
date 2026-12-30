using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Cloud;

[DbContext(typeof(CloudDbContext))]
[Migration("20270106010001_CloudAccessSettings")]
public sealed class CloudAccessSettings : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE public.access_settings(
          tenant uuid NOT NULL, branch uuid NOT NULL, member uuid NOT NULL,
          operation uuid NOT NULL, actor uuid NOT NULL, version int NOT NULL CHECK(version>0),
          kind text NOT NULL CHECK(kind IN ('visits','enrollment')),
          installation uuid, mapping uuid, body jsonb NOT NULL CHECK(jsonb_typeof(body)='object'),
          recorded timestamptz NOT NULL DEFAULT clock_timestamp(),
          PRIMARY KEY(tenant,operation),
          FOREIGN KEY(tenant,branch,member) REFERENCES public.members(tenant,branch,id),
          FOREIGN KEY(tenant,branch,installation,mapping) REFERENCES public.device_activity(tenant,branch,installation,operation),
          FOREIGN KEY(tenant,branch,member,mapping) REFERENCES public.device_activity(tenant,branch,member,operation),
          CHECK((kind='visits' AND mapping IS NULL AND installation IS NULL) OR
                (kind='enrollment' AND mapping IS NOT NULL AND installation IS NOT NULL)));
        CREATE UNIQUE INDEX access_setting_revision ON public.access_settings
          (tenant,branch,kind,coalesce(mapping,member),version);
        ALTER TABLE public.access_settings ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.access_settings FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.access_settings TO gym_cloud
          USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid)
          WITH CHECK (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid);
        GRANT SELECT,INSERT ON public.access_settings TO gym_cloud;
        """);
    protected override void Down(MigrationBuilder migration) => throw new NotSupportedException("Preserve settings history.");
}
