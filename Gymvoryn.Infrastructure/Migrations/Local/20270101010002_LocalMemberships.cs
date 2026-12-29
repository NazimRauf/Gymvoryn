using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Local;

[DbContext(typeof(LocalDbContext))]
[Migration("20270101010002_LocalMemberships")]
public sealed class LocalMemberships : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE public.membership_events(
          tenant uuid NOT NULL,branch uuid NOT NULL,operation uuid NOT NULL,
          revision bigint NOT NULL,
          stream text NOT NULL,version integer NOT NULL CHECK(version>0),
          member uuid,plan_id uuid,starts date,ends date,data jsonb NOT NULL,
          PRIMARY KEY(tenant,operation), UNIQUE(tenant,branch,operation),
          UNIQUE(tenant,branch,stream,version), UNIQUE(tenant,revision),
          CHECK((member IS NULL AND plan_id IS NULL AND starts IS NULL AND ends IS NULL)
             OR (member IS NOT NULL AND plan_id IS NOT NULL AND starts IS NOT NULL AND ends IS NOT NULL AND starts<ends)),
          FOREIGN KEY(tenant,branch) REFERENCES public."Branches"("TenantId","Id"),
          FOREIGN KEY(tenant,branch,member) REFERENCES public.members(tenant,branch,id),
          FOREIGN KEY(tenant,branch,plan_id) REFERENCES public.membership_events(tenant,branch,operation));
        CREATE INDEX membership_expiration ON public.membership_events(tenant,branch,ends);
        ALTER TABLE public.membership_events ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.membership_events FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.membership_events TO gym_local
          USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid AND tenant=(SELECT tenant_id FROM public.local_binding) AND branch=(SELECT i."BranchId" FROM public."Installations" i JOIN public.local_binding l ON l.installation_id=i."Id" AND l.tenant_id=i."TenantId"));
        GRANT SELECT,INSERT ON public.membership_events TO gym_local;
        """);
    protected override void Down(MigrationBuilder migration) => throw new NotSupportedException("Preserve agreements.");
}
