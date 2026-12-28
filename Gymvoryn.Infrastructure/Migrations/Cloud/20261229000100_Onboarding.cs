using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Cloud;

[DbContext(typeof(CloudDbContext))]
[Migration("20261229000100_Onboarding")]
public sealed class Onboarding : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE public."Tenants" ADD COLUMN preferences jsonb,
            ADD COLUMN founding_owner uuid,
            ADD COLUMN operation_id uuid UNIQUE,
            ADD CONSTRAINT owner_account FOREIGN KEY ("Id",founding_owner)
                REFERENCES public."Accounts" ("ScopeId","Id") DEFERRABLE INITIALLY DEFERRED;
        GRANT SELECT, INSERT ON public."Tenants" TO gym_console;
        CREATE POLICY directory ON public."Tenants" TO gym_console USING (true) WITH CHECK (true);
        GRANT UPDATE ("Details_Name","Details_ContactEmail","Details_TimeZoneId","Details_Currency",
            preferences,"UpdatedAtUtc","Version") ON public."Tenants" TO gym_console, gym_cloud;
        GRANT UPDATE ("Status") ON public."Tenants" TO gym_console;
        CREATE POLICY provision ON public."Accounts" FOR INSERT TO gym_console WITH CHECK (
            "ScopeId" = "TenantId" AND "Role" = 'GymOwner' AND NOT "Active"
            AND "PasswordHash" IS NULL AND "InviteHash" IS NOT NULL AND "InviteUntil" IS NOT NULL
            AND "CustomId" IS NULL AND "InstallationId" IS NULL
            AND EXISTS (SELECT FROM public."Tenants" t WHERE t."Id" = "Accounts"."ScopeId"
                AND t.founding_owner = "Accounts"."Id"));
        ALTER TABLE public."Tenants" ADD COLUMN owner_active boolean,
            ADD COLUMN default_branch uuid,
            ADD CONSTRAINT preferred_branch FOREIGN KEY ("Id",default_branch)
                REFERENCES public."Branches" ("TenantId","Id") DEFERRABLE INITIALLY DEFERRED;
        GRANT UPDATE (default_branch) ON public."Tenants" TO gym_cloud, gym_console;
        GRANT UPDATE (owner_active) ON public."Tenants" TO gym_cloud;
        CREATE FUNCTION public.update_owner_state() RETURNS trigger LANGUAGE plpgsql AS $body$
        BEGIN
            IF NEW."Role" = 'GymOwner' AND NEW."TenantId" IS NOT NULL THEN
                UPDATE public."Tenants" SET owner_active = NEW."Active","Version"="Version"+1,"UpdatedAtUtc"=now()
                WHERE "Id"=NEW."TenantId" AND founding_owner=NEW."Id" AND "Status"<>3;
            END IF;
            RETURN NEW;
        END $body$;
        CREATE TRIGGER owner_status AFTER UPDATE OF "Active" ON public."Accounts"
            FOR EACH ROW WHEN (OLD."Active" IS DISTINCT FROM NEW."Active")
            EXECUTE FUNCTION public.update_owner_state();
        ALTER TABLE public."Branches" ADD COLUMN phone varchar(32);
        GRANT SELECT ("Id","TenantId","Code","Name","Address","Version","Status",phone),
            INSERT ("Id","TenantId","Code","Name","Address","Version","Status",phone,"CreatedAtUtc")
            ON public."Branches" TO gym_console;
        GRANT UPDATE ("Name","Address",phone) ON public."Branches" TO gym_console, gym_cloud;
        GRANT UPDATE ("Status","UpdatedAtUtc","Version") ON public."Branches" TO gym_console;
        CREATE POLICY branch_admin ON public."Branches" TO gym_console
            USING ("TenantId" = nullif(current_setting('gym.tenant_id',true),'')::uuid)
            WITH CHECK ("TenantId" = nullif(current_setting('gym.tenant_id',true),'')::uuid);
        CREATE FUNCTION public.directory_branch_total() RETURNS bigint LANGUAGE plpgsql
            SECURITY INVOKER SET search_path=pg_catalog AS $body$
        DECLARE gym_id uuid; total bigint := 0; previous text := current_setting('gym.tenant_id',true);
        BEGIN
            FOR gym_id IN SELECT "Id" FROM public."Tenants" LOOP
                PERFORM set_config('gym.tenant_id',gym_id::text,true);
                total := total + (SELECT count("Id") FROM public."Branches" WHERE "TenantId"=gym_id);
            END LOOP;
            PERFORM set_config('gym.tenant_id',coalesce(previous,''),true);
            RETURN total;
        END $body$;
        REVOKE ALL ON FUNCTION public.directory_branch_total() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION public.directory_branch_total() TO gym_console;
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Restore the pre-onboarding backup to preserve owner associations.");
}
