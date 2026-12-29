using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Local;

[DbContext(typeof(LocalDbContext))]
[Migration("20261229010001_LocalSync")]
public sealed class LocalSync : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE public."Inbox" ADD COLUMN fingerprint text, ADD COLUMN outcome text;
        ALTER TABLE public."Outbox" ADD COLUMN payload jsonb, ADD COLUMN dependency uuid,
            ADD COLUMN issue text, ADD COLUMN competing jsonb, ADD COLUMN history jsonb NOT NULL DEFAULT '[]';
        ALTER TABLE public."Checkpoints" ADD COLUMN cursor_token text, ADD COLUMN base_version bigint,
            ADD COLUMN contact timestamptz, ADD COLUMN completed timestamptz, ADD COLUMN pending integer,
            ADD COLUMN failures integer, ADD COLUMN conflicts integer, ADD COLUMN issue text,
            ADD COLUMN command_id uuid, ADD COLUMN command text, ADD COLUMN target uuid, ADD COLUMN profile jsonb;
        GRANT UPDATE (cursor_token,base_version,contact,completed,pending,failures,conflicts,issue,command_id,command,target,profile)
            ON public."Checkpoints" TO gym_local;
        GRANT UPDATE (issue,competing,history) ON public."Outbox" TO gym_local;
        GRANT UPDATE ("Name","Address") ON public."Branches" TO gym_local;
        GRANT UPDATE ("Details_Name","Details_ContactEmail","Details_Currency","Details_TimeZoneId","Version","UpdatedAtUtc")
            ON public."Tenants" TO gym_local;
        CREATE FUNCTION public.gym_queue_branch() RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog AS $body$
        DECLARE src uuid; base bigint; parent uuid; op uuid:=gen_random_uuid();
        BEGIN
            IF current_setting('gym.importing',true)='yes' THEN RETURN NEW; END IF;
            SELECT i."Id",c.base_version INTO src,base FROM public.local_binding l
              JOIN public."Installations" i ON i."TenantId"=l.tenant_id AND i."Id"=l.installation_id
              JOIN public."Checkpoints" c ON c."TenantId"=l.tenant_id AND c."InstallationId"=l.installation_id
              WHERE l.tenant_id=NEW."TenantId" AND i."BranchId"=NEW."Id" AND i."Status"=1 FOR UPDATE OF c;
            IF base IS NULL OR NEW."Status"<>1 THEN
              RAISE EXCEPTION 'Bootstrap required' USING ERRCODE='42501';
            END IF;
            SELECT "OperationId","CloudRevision"+1 INTO parent,base FROM public."Outbox"
              WHERE "TenantId"=NEW."TenantId" AND "EntityId"=NEW."Id" AND payload IS NOT NULL AND "State"<>4 AND issue IS DISTINCT FROM 'superseded'
              ORDER BY "EntityVersion" DESC LIMIT 1;
            IF parent IS NULL THEN
              SELECT base_version INTO base FROM public."Checkpoints"
                WHERE "TenantId"=NEW."TenantId" AND "InstallationId"=src;
            END IF;
            INSERT INTO public."Outbox" ("TenantId","OperationId","EntityId","Kind","OriginInstallationId",
              "EntityVersion","CloudRevision","SchemaVersion","CreatedAtUtc","State","Attempts",payload,dependency)
              VALUES(NEW."TenantId",op,NEW."Id",2,src,NEW."Version",base,1,clock_timestamp(),1,0,
                jsonb_build_object('name',NEW."Name",'address',NEW."Address"),parent);
            RETURN NEW;
        END $body$;
        CREATE TRIGGER queue_branch AFTER UPDATE OF "Name","Address" ON public."Branches"
            FOR EACH ROW WHEN (NEW."Name" IS DISTINCT FROM OLD."Name" OR NEW."Address" IS DISTINCT FROM OLD."Address")
            EXECUTE FUNCTION public.gym_queue_branch();
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Preserve queued operations and use a reviewed forward migration.");
}
