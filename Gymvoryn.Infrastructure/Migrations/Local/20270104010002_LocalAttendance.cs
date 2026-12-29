using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Local;

[DbContext(typeof(LocalDbContext))]
[Migration("20270104010002_LocalAttendance")]
public sealed class LocalAttendance : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE UNIQUE INDEX installation_branch_scope ON public."Installations"("TenantId","BranchId","Id");
        CREATE TABLE public.device_activity(
          tenant uuid NOT NULL, branch uuid NOT NULL, operation uuid NOT NULL,
          kind text NOT NULL, actor uuid NOT NULL, at_utc timestamptz NOT NULL, day date NOT NULL,
          installation uuid, device uuid, member uuid, target uuid, code text,
          payload jsonb NOT NULL, PRIMARY KEY(tenant,operation),
          UNIQUE(tenant,branch,installation,operation),
          UNIQUE(tenant,branch,member,operation),
          FOREIGN KEY(tenant,branch) REFERENCES public."Branches"("TenantId","Id"),
          FOREIGN KEY(tenant,branch,member) REFERENCES public.members(tenant,branch,id),
          FOREIGN KEY(tenant,branch,installation) REFERENCES public."Installations"("TenantId","BranchId","Id"),
          FOREIGN KEY(tenant,branch,installation,device) REFERENCES public.device_activity(tenant,branch,installation,operation),
          FOREIGN KEY(tenant,branch,member,target) REFERENCES public.device_activity(tenant,branch,member,operation),
          CHECK (CASE kind
            WHEN 'register' THEN installation IS NOT NULL AND device IS NULL AND code IS NOT NULL
            WHEN 'map' THEN installation IS NOT NULL AND device IS NOT NULL AND member IS NOT NULL AND code IS NOT NULL
            WHEN 'edit' THEN installation IS NOT NULL AND device IS NOT NULL
            WHEN 'diagnose' THEN installation IS NOT NULL AND device IS NOT NULL
            WHEN 'correct' THEN member IS NOT NULL AND target IS NOT NULL
            ELSE kind IN ('in','out') AND member IS NOT NULL AND target IS NULL END));
        CREATE UNIQUE INDEX device_codes ON public.device_activity(tenant,code) WHERE kind='register';
        CREATE UNIQUE INDEX user_codes ON public.device_activity(tenant,device,code) WHERE kind='map';
        CREATE UNIQUE INDEX mapped_member ON public.device_activity(tenant,device,member) WHERE kind='map';
        CREATE UNIQUE INDEX attendance_corrected ON public.device_activity(tenant,target) WHERE kind='correct';
        CREATE INDEX activity_history ON public.device_activity(tenant,branch,day,at_utc);
        ALTER TABLE public.device_activity ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.device_activity FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.device_activity TO gym_local
          USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid AND tenant=(SELECT tenant_id FROM public.local_binding)
          AND branch=(SELECT i."BranchId" FROM public."Installations" i JOIN public.local_binding l ON l.installation_id=i."Id" AND l.tenant_id=i."TenantId")
          AND (installation IS NULL OR installation=(SELECT installation_id FROM public.local_binding)));
        GRANT SELECT,INSERT ON public.device_activity TO gym_local;
        ALTER TABLE public.device_activity ADD COLUMN revision bigint GENERATED ALWAYS AS IDENTITY;
        CREATE INDEX device_revision ON public.device_activity(tenant,branch,revision);
        CREATE TABLE public.simulation_log(
          tenant uuid NOT NULL,branch uuid NOT NULL,installation uuid NOT NULL,
          device uuid NOT NULL, operation uuid NOT NULL, kind text NOT NULL,
          revision bigint GENERATED ALWAYS AS IDENTITY, recorded timestamptz NOT NULL DEFAULT clock_timestamp(),
          body jsonb NOT NULL, PRIMARY KEY(tenant,installation,kind,operation),
          CHECK(kind IN ('replica','scan','ack','command','result','cancel','secret','health')),
          FOREIGN KEY(tenant,branch,installation) REFERENCES public."Installations"("TenantId","BranchId","Id"));
        CREATE INDEX simulation_queue ON public.simulation_log(tenant,installation,kind,revision);
        ALTER TABLE public.simulation_log ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.simulation_log FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.simulation_log TO gym_local USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid AND tenant=(SELECT tenant_id FROM public.local_binding)
          AND installation=(SELECT installation_id FROM public.local_binding)
          AND branch=(SELECT "BranchId" FROM public."Installations" WHERE "Id"=installation));
        GRANT SELECT,INSERT ON public.simulation_log TO gym_local;
        """);

    protected override void Down(MigrationBuilder migration) => throw new NotSupportedException("Preserve attendance history.");
}
