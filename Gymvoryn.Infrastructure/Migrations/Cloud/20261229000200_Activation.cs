using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Cloud;

[DbContext(typeof(CloudDbContext))]
[Migration("20261229000200_Activation")]
public sealed class Activation : Migration
{
    protected override void Up(MigrationBuilder migration)
    {
        migration.Sql("""
            ALTER TABLE public."Installations" DROP CONSTRAINT valid_entity,
              ADD CONSTRAINT valid_entity CHECK ("Version">0 AND "Status" BETWEEN 1 AND 5
                AND "Id" <> '00000000-0000-0000-0000-000000000000');
            CREATE TABLE public.installation_keys (
                tenant uuid NOT NULL, installation uuid NOT NULL,
                invitation text UNIQUE, deadline timestamptz, public_key text UNIQUE,
                activated timestamptz, valid_until timestamptz, last_seen timestamptz,
                app_version varchar(40), predecessor uuid,
                PRIMARY KEY (tenant,installation),
                FOREIGN KEY (tenant,installation) REFERENCES public."Installations" ("TenantId","Id"),
                FOREIGN KEY (tenant,predecessor) REFERENCES public."Installations" ("TenantId","Id"),
                CHECK ((invitation IS NULL) = (deadline IS NULL))
            );
            CREATE TABLE public.installation_challenges (
                tenant uuid NOT NULL, installation uuid NOT NULL,
                nonce text PRIMARY KEY, purpose text NOT NULL CHECK (purpose IN ('activate','snapshot','health')),
                version bigint NOT NULL, public_key text NOT NULL, expires timestamptz NOT NULL,
                used boolean NOT NULL DEFAULT false,
                FOREIGN KEY (tenant,installation) REFERENCES public.installation_keys (tenant,installation)
            );
            GRANT SELECT, INSERT ON public."Installations", public.installation_keys,
              public.installation_challenges TO gym_console;
            GRANT UPDATE ("Status","Version","UpdatedAtUtc") ON public."Installations" TO gym_console;
            GRANT UPDATE (invitation,deadline,public_key,activated,valid_until,last_seen,app_version)
              ON public.installation_keys TO gym_console;
            GRANT UPDATE (used) ON public.installation_challenges TO gym_console;
            CREATE POLICY manage_installation ON public."Installations" TO gym_console
              USING ("TenantId"=nullif(current_setting('gym.tenant_id',true),'')::uuid)
              WITH CHECK ("TenantId"=nullif(current_setting('gym.tenant_id',true),'')::uuid);
            """);
        foreach (var table in new[] { "installation_keys", "installation_challenges" })
            migration.Sql($"""
                ALTER TABLE public.{table} ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.{table} FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON public.{table} TO gym_console
                  USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid)
                  WITH CHECK (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid);
                """);
    }

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Restore a consistent backup or apply a forward migration.");
}
