using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Cloud;

[DbContext(typeof(CloudDbContext))]
[Migration("20261229010000_CloudSync")]
public sealed class CloudSync : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE public."Inbox" ADD COLUMN fingerprint text, ADD COLUMN outcome text;
        ALTER TABLE public."Outbox" ADD COLUMN payload jsonb, ADD COLUMN dependency uuid,
            ADD COLUMN issue text, ADD COLUMN competing jsonb, ADD COLUMN history jsonb NOT NULL DEFAULT '[]';
        ALTER TABLE public."Checkpoints" ADD COLUMN cursor_token text, ADD COLUMN base_version bigint,
            ADD COLUMN contact timestamptz, ADD COLUMN completed timestamptz, ADD COLUMN pending integer,
            ADD COLUMN failures integer, ADD COLUMN conflicts integer, ADD COLUMN issue text,
            ADD COLUMN review jsonb, ADD COLUMN errors jsonb NOT NULL DEFAULT '[]', ADD COLUMN command_id uuid, ADD COLUMN command text, ADD COLUMN target uuid, ADD COLUMN profile jsonb;
        GRANT UPDATE (cursor_token,base_version,contact,completed,pending,failures,conflicts,issue,review,errors,command_id,command,target,profile)
            ON public."Checkpoints" TO gym_cloud;
        GRANT UPDATE (issue,competing,history) ON public."Outbox" TO gym_cloud;
        ALTER TABLE public.installation_challenges DROP CONSTRAINT installation_challenges_purpose_check,
          ADD CONSTRAINT installation_challenges_purpose_check CHECK (purpose IN ('activate','snapshot','health','sync'));
        CREATE TABLE public.sync_heads (
            tenant uuid PRIMARY KEY REFERENCES public."Tenants"("Id"), revision bigint NOT NULL CHECK(revision>0));
        CREATE TABLE public.sync_feed (
            tenant uuid NOT NULL REFERENCES public."Tenants"("Id"), revision bigint NOT NULL,
            branch uuid, operation uuid NOT NULL, entity_version bigint NOT NULL,
            payload jsonb NOT NULL, event_time timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY(tenant,revision), UNIQUE(tenant,operation),
            FOREIGN KEY(tenant,branch) REFERENCES public."Branches"("TenantId","Id"));
        CREATE INDEX sync_branch ON public.sync_feed(tenant,branch,revision);
        ALTER TABLE public.sync_heads ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.sync_heads FORCE ROW LEVEL SECURITY;
        ALTER TABLE public.sync_feed ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.sync_feed FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.sync_heads TO gym_cloud,gym_console
            USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid)
            WITH CHECK (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid);
        CREATE POLICY tenant_scope ON public.sync_feed TO gym_cloud,gym_console
            USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid)
            WITH CHECK (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid);
        GRANT SELECT,INSERT,UPDATE(revision) ON public.sync_heads TO gym_cloud,gym_console;
        CREATE POLICY registry_head ON public.sync_heads TO gym_platform USING (true) WITH CHECK (true);
        CREATE POLICY registry_feed ON public.sync_feed FOR INSERT TO gym_platform WITH CHECK (branch IS NULL);
        GRANT SELECT,INSERT,UPDATE(revision) ON public.sync_heads TO gym_platform;
        GRANT INSERT ON public.sync_feed TO gym_platform;
        GRANT SELECT ON public.sync_feed TO gym_cloud;
        GRANT INSERT ON public.sync_feed TO gym_cloud,gym_console;
        CREATE FUNCTION public.gym_publish() RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog AS $body$
        DECLARE t uuid; b uuid; r bigint; data jsonb; op uuid;
        BEGIN
            IF TG_TABLE_NAME='Branches' THEN
                t:=NEW."TenantId"; b:=NEW."Id";
                data:=jsonb_build_object('name',NEW."Name",'address',NEW."Address",'status',NEW."Status");
            ELSE
                t:=NEW."Id";
                data:=jsonb_build_object('name',NEW."Details_Name",'email',NEW."Details_ContactEmail",
                  'currency',NEW."Details_Currency",'zone',NEW."Details_TimeZoneId",'status',NEW."Status",
                  'preferences',NEW.preferences);
            END IF;
            IF current_user <> 'gym_platform' AND t IS DISTINCT FROM nullif(current_setting('gym.tenant_id',true),'')::uuid THEN
                RAISE EXCEPTION 'Publication scope required' USING ERRCODE='42501';
            END IF;
            INSERT INTO public.sync_heads(tenant,revision) VALUES(t,1)
                ON CONFLICT(tenant) DO UPDATE SET revision=public.sync_heads.revision+1 RETURNING revision INTO r;
            op:=coalesce(nullif(current_setting('gym.operation',true),'')::uuid,gen_random_uuid());
            INSERT INTO public.sync_feed(tenant,revision,branch,operation,entity_version,payload)
                VALUES(t,r,b,op,NEW."Version",data);
            RETURN NEW;
        END $body$;
        CREATE TRIGGER publish_branch AFTER UPDATE ON public."Branches" FOR EACH ROW EXECUTE FUNCTION public.gym_publish();
        CREATE TRIGGER publish_profile AFTER UPDATE ON public."Tenants" FOR EACH ROW EXECUTE FUNCTION public.gym_publish();
        GRANT SELECT ("TenantId","InstallationId","CloudRevision",contact,completed,pending,failures,conflicts,issue,errors,command)
          ON public."Checkpoints" TO gym_console;
        CREATE POLICY sync_summary ON public."Checkpoints" FOR SELECT TO gym_console
          USING ("TenantId"=nullif(current_setting('gym.tenant_id',true),'')::uuid);
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Preserve queued operations and use a reviewed forward migration.");
}
