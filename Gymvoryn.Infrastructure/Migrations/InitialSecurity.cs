using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations;

// Frozen alongside the initial migrations. Change policy in a subsequent migration.
internal static class InitialSecurity
{
    internal static void Apply(MigrationBuilder migration, bool local)
    {
        var runtime = local ? "gym_local" : "gym_cloud";
        var registry = local ? "gym_local_setup" : "gym_platform";
        migration.Sql($"""
            REVOKE CREATE ON SCHEMA public FROM PUBLIC;
            GRANT USAGE ON SCHEMA public TO {runtime}, {registry};
            ALTER TABLE public."Tenants" ADD CONSTRAINT details_required CHECK (
              length(trim("Details_Name")) > 0 AND length(trim("Details_ContactEmail")) > 0
              AND length(trim("Details_TimeZoneId")) > 0 AND "Details_Currency" ~ '^[A-Z][A-Z][A-Z]$');
            ALTER TABLE public."Branches" ADD CONSTRAINT branch_required CHECK (
              length(trim("Name")) > 0 AND length(trim("Address")) > 0);
            ALTER TABLE public."Installations" ADD CONSTRAINT installation_required CHECK (length(trim("Name")) > 0);
            """);

        if (local)
            migration.Sql("""
                CREATE TABLE public.local_binding (
                    singleton boolean PRIMARY KEY DEFAULT true CHECK (singleton),
                    tenant_id uuid UNIQUE NOT NULL,
                    installation_id uuid NOT NULL CHECK (installation_id <> '00000000-0000-0000-0000-000000000000'),
                    UNIQUE (tenant_id, installation_id)
                );
                ALTER TABLE public."Tenants" ADD FOREIGN KEY ("Id") REFERENCES public.local_binding(tenant_id);
                ALTER TABLE public."Installations" ADD FOREIGN KEY ("TenantId","Id")
                    REFERENCES public.local_binding(tenant_id, installation_id);
                REVOKE ALL ON public.local_binding FROM PUBLIC;
                GRANT SELECT ON public.local_binding TO gym_local;
                GRANT SELECT, INSERT ON public.local_binding TO gym_local_setup;
                """);

        foreach (var table in new[] { "Tenants", "Branches", "Installations", "Audit", "Checkpoints", "Inbox", "Outbox" })
        {
            var key = table == "Tenants" ? "Id" : "TenantId";
            var predicate = $"\"{key}\" = nullif(current_setting('gym.tenant_id', true), '')::uuid";
            if (local) predicate += $" AND EXISTS (SELECT FROM public.local_binding b WHERE b.tenant_id = \"{key}\")";
            migration.Sql($"""
                REVOKE ALL ON public."{table}" FROM PUBLIC, {runtime}, {registry};
                ALTER TABLE public."{table}" ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public."{table}" FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON public."{table}" TO {runtime}
                    USING ({predicate}) WITH CHECK ({predicate});
                GRANT SELECT ON public."{table}" TO {runtime};
                """);
        }

        migration.Sql($"""
            GRANT INSERT ON public."Branches", public."Audit", public."Inbox", public."Outbox", public."Checkpoints" TO {runtime};
            GRANT UPDATE ("Status","UpdatedAtUtc","Version") ON public."Branches" TO {runtime};
            GRANT UPDATE ("Attempts","State","RetryAtUtc","AcknowledgedAtUtc","CloudRevision")
                ON public."Inbox", public."Outbox" TO {runtime};
            GRANT UPDATE ("CloudRevision","UpdatedAtUtc") ON public."Checkpoints" TO {runtime};
            GRANT SELECT, INSERT ON public."Tenants", public."Installations" TO {registry};
            GRANT UPDATE ("Status","UpdatedAtUtc","Version") ON public."Installations" TO {registry};
            GRANT UPDATE ("Status","UpdatedAtUtc","Version","Details_Name","Details_ContactEmail",
                "Details_TimeZoneId","Details_Currency") ON public."Tenants" TO {registry};
            CREATE POLICY registry ON public."Tenants" TO {registry} USING (true) WITH CHECK (true);
            CREATE POLICY registry ON public."Installations" TO {registry} USING (true) WITH CHECK (true);

            CREATE FUNCTION public.gym_version() RETURNS trigger LANGUAGE plpgsql AS $body$
            BEGIN
              IF NEW."Version" <= OLD."Version" OR NEW."UpdatedAtUtc" IS NULL OR OLD."Status" = 3 THEN
                RAISE EXCEPTION 'Invalid version or terminal state' USING ERRCODE = '23514';
              END IF;
              RETURN NEW;
            END $body$;
            CREATE TRIGGER version_check BEFORE UPDATE ON public."Branches" FOR EACH ROW EXECUTE FUNCTION public.gym_version();
            CREATE TRIGGER version_check BEFORE UPDATE ON public."Tenants" FOR EACH ROW EXECUTE FUNCTION public.gym_version();
            CREATE TRIGGER version_check BEFORE UPDATE ON public."Installations" FOR EACH ROW EXECUTE FUNCTION public.gym_version();

            CREATE FUNCTION public.gym_check_reference() RETURNS trigger LANGUAGE plpgsql AS $body$
            BEGIN
              IF NOT (CASE NEW."Kind"
                WHEN 1 THEN NEW."EntityId" = NEW."TenantId"
                WHEN 2 THEN EXISTS (SELECT FROM public."Branches" WHERE "TenantId" = NEW."TenantId" AND "Id" = NEW."EntityId")
                WHEN 3 THEN EXISTS (SELECT FROM public."Installations" WHERE "TenantId" = NEW."TenantId" AND "Id" = NEW."EntityId")
                ELSE false END) THEN
                RAISE EXCEPTION 'Invalid resource' USING ERRCODE = '23503';
              END IF;
              RETURN NEW;
            END $body$;
            CREATE CONSTRAINT TRIGGER reference_check AFTER INSERT ON public."Outbox"
              DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.gym_check_reference();
            CREATE CONSTRAINT TRIGGER reference_check AFTER INSERT ON public."Inbox"
              DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.gym_check_reference();
            CREATE CONSTRAINT TRIGGER reference_check AFTER INSERT ON public."Audit"
              DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.gym_check_reference();
            """);
    }
}
