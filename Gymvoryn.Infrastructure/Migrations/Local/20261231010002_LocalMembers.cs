using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Local;

[DbContext(typeof(LocalDbContext))]
[Migration("20261231010002_LocalMembers")]
public sealed class LocalMembers : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE public.members(
         tenant uuid NOT NULL,id uuid NOT NULL,branch uuid NOT NULL,number text NOT NULL,
         registered date NOT NULL,status integer NOT NULL CHECK(status BETWEEN 1 AND 5),
         version bigint NOT NULL CHECK(version>0),profile jsonb NOT NULL CHECK(length(profile->>'name')>0),
         phone text NOT NULL,created timestamptz NOT NULL DEFAULT now(),updated timestamptz NOT NULL DEFAULT now(),
         PRIMARY KEY(tenant,id), UNIQUE(tenant,number), UNIQUE(tenant,branch,id),
         FOREIGN KEY(tenant,branch) REFERENCES public."Branches"("TenantId","Id"));
        CREATE INDEX members_search ON public.members(tenant,branch,status,registered DESC);
        CREATE INDEX members_name ON public.members(tenant,lower(profile->>'name') text_pattern_ops);
        CREATE INDEX members_email ON public.members(tenant,lower(profile#>>'{contact,email}') text_pattern_ops);
        CREATE INDEX members_phone ON public.members(tenant,phone text_pattern_ops);
        CREATE TABLE public.member_events(
         tenant uuid NOT NULL,operation uuid NOT NULL,member uuid NOT NULL,branch uuid NOT NULL,
         revision bigint GENERATED ALWAYS AS IDENTITY,actor uuid NOT NULL,at timestamptz NOT NULL DEFAULT now(),
         action text NOT NULL,reason text,previous integer,status integer NOT NULL,version bigint NOT NULL,
         digest text NOT NULL,PRIMARY KEY(tenant,operation),UNIQUE(tenant,revision),
         FOREIGN KEY(tenant,branch,member) REFERENCES public.members(tenant,branch,id));
        CREATE INDEX member_history ON public.member_events(tenant,member,revision);
        CREATE TABLE public.member_files(
         tenant uuid NOT NULL,id uuid NOT NULL,member uuid NOT NULL,branch uuid NOT NULL,category text NOT NULL,
         digest text NOT NULL,content bytea NOT NULL CHECK(octet_length(content) BETWEEN 1 AND 2097152),
         created timestamptz NOT NULL DEFAULT now(),PRIMARY KEY(tenant,id),
         FOREIGN KEY(tenant,branch,member) REFERENCES public.members(tenant,branch,id));
        CREATE TABLE public.member_slots(
         tenant uuid NOT NULL,id uuid NOT NULL,branch uuid NOT NULL,installation uuid NOT NULL,
         spent boolean NOT NULL DEFAULT false, PRIMARY KEY(tenant,id),
         FOREIGN KEY(tenant,installation) REFERENCES public."Installations"("TenantId","Id"),
         FOREIGN KEY(tenant,branch) REFERENCES public."Branches"("TenantId","Id"));
        CREATE TABLE public.member_devices(
         tenant uuid NOT NULL,installation uuid NOT NULL,branch uuid NOT NULL,position bigint NOT NULL DEFAULT 0,
         state jsonb NOT NULL DEFAULT '{}',PRIMARY KEY(tenant,installation),
         FOREIGN KEY(tenant,installation) REFERENCES public."Installations"("TenantId","Id"),
         FOREIGN KEY(tenant,branch) REFERENCES public."Branches"("TenantId","Id"));
        ALTER TABLE public.members ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.members FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.members TO gym_local
         USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid AND tenant=(SELECT tenant_id FROM public.local_binding) AND branch=(SELECT i."BranchId" FROM public."Installations" i JOIN public.local_binding l ON l.installation_id=i."Id" AND l.tenant_id=i."TenantId"));
        GRANT SELECT,INSERT ON public.members TO gym_local;
        ALTER TABLE public.member_events ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.member_events FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.member_events TO gym_local
         USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid AND tenant=(SELECT tenant_id FROM public.local_binding) AND branch=(SELECT i."BranchId" FROM public."Installations" i JOIN public.local_binding l ON l.installation_id=i."Id" AND l.tenant_id=i."TenantId"));
        GRANT SELECT,INSERT ON public.member_events TO gym_local;
        ALTER TABLE public.member_files ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.member_files FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.member_files TO gym_local
         USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid AND tenant=(SELECT tenant_id FROM public.local_binding) AND branch=(SELECT i."BranchId" FROM public."Installations" i JOIN public.local_binding l ON l.installation_id=i."Id" AND l.tenant_id=i."TenantId"));
        GRANT SELECT,INSERT ON public.member_files TO gym_local;
        ALTER TABLE public.member_slots ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.member_slots FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.member_slots TO gym_local
         USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid AND tenant=(SELECT tenant_id FROM public.local_binding) AND branch=(SELECT i."BranchId" FROM public."Installations" i JOIN public.local_binding l ON l.installation_id=i."Id" AND l.tenant_id=i."TenantId"));
        GRANT SELECT,INSERT ON public.member_slots TO gym_local;
        ALTER TABLE public.member_devices ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.member_devices FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.member_devices TO gym_local
         USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid AND tenant=(SELECT tenant_id FROM public.local_binding) AND branch=(SELECT i."BranchId" FROM public."Installations" i JOIN public.local_binding l ON l.installation_id=i."Id" AND l.tenant_id=i."TenantId"));
        GRANT SELECT,INSERT ON public.member_devices TO gym_local;
        GRANT UPDATE(status,version,profile,phone,updated) ON public.members TO gym_local;
        GRANT UPDATE(spent) ON public.member_slots TO gym_local;
        GRANT UPDATE(position,state) ON public.member_devices TO gym_local;
        """);
    protected override void Down(MigrationBuilder migration) => throw new NotSupportedException("Preserve license history.");
}
