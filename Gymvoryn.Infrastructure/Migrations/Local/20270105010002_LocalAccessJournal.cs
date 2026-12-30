using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Local;

[DbContext(typeof(LocalDbContext))]
[Migration("20270105010002_LocalAccessJournal")]
public sealed class LocalAccessJournal : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE public.access_journal(
            tenant uuid NOT NULL, branch uuid NOT NULL, installation uuid NOT NULL,
            controller uuid NOT NULL, operation uuid NOT NULL,
            kind text NOT NULL CHECK(kind IN ('policy','event','receipt','reconcile')),
            version int NOT NULL CHECK(version>0), actor uuid NOT NULL,
            revision bigint GENERATED ALWAYS AS IDENTITY, body jsonb NOT NULL,
            source_revision bigint NOT NULL DEFAULT 0 CHECK(source_revision>=0),
            recorded timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY(tenant,installation,kind,operation),
            FOREIGN KEY(tenant,branch,installation) REFERENCES public."Installations"("TenantId","BranchId","Id"),
            CHECK(jsonb_typeof(body)='object'),
            CHECK(kind!='policy' OR (jsonb_typeof(body->'doors')='array' AND
                jsonb_array_length(body->'doors') BETWEEN 1 AND 32 AND body ? 'groups' AND body ? 'doors')));
        CREATE UNIQUE INDEX access_revision ON public.access_journal(tenant,controller,version) WHERE kind='policy';
        CREATE INDEX access_history ON public.access_journal(tenant,branch,installation,kind,revision);
        ALTER TABLE public.access_journal ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.access_journal FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.access_journal TO gym_local
          USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid
            AND tenant=(SELECT tenant_id FROM public.local_binding)
            AND installation=(SELECT installation_id FROM public.local_binding)
            AND branch=(SELECT "BranchId" FROM public."Installations" WHERE "Id"=installation));
        GRANT SELECT, INSERT ON public.access_journal TO gym_local;
        """);

    protected override void Down(MigrationBuilder migration) => throw new NotSupportedException("Preserve access audit history.");
}
