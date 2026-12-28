using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations;

internal static class IdentitySecurity
{
    internal static void Apply(MigrationBuilder migration, bool local)
    {
        var runtime = local ? "gym_local" : "gym_cloud";
        var owner = local ? "gym_local_setup" : "gym_console";
        var tenant = """
            "ScopeId" <> '00000000-0000-0000-0000-000000000000'
            AND "ScopeId" = nullif(current_setting('gym.tenant_id', true), '')::uuid
            """;
        var admin = """
            "ScopeId" = '00000000-0000-0000-0000-000000000000'
            """;
        if (local)
        {
            admin = """EXISTS (SELECT FROM public.local_binding b WHERE b.tenant_id = "ScopeId")""";
            tenant += " AND " + admin;
        }

        migration.Sql($"GRANT USAGE ON SCHEMA public TO {owner};");
        foreach (var table in new[] { "Accounts", "AccessSessions", "BranchGrants", "CustomRoles", "SecurityEvents" })
        {
            migration.Sql($"""
                REVOKE ALL ON public."{table}" FROM PUBLIC, {runtime}, {owner};
                ALTER TABLE public."{table}" ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public."{table}" FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON public."{table}" TO {runtime}
                    USING ({tenant}) WITH CHECK ({tenant});
                CREATE POLICY identity_admin ON public."{table}" TO {owner}
                    USING ({admin}) WITH CHECK ({admin});
                """);
        }
        migration.Sql($"""
            GRANT SELECT ON "Accounts","AccessSessions","BranchGrants","CustomRoles","SecurityEvents" TO {runtime};
            GRANT INSERT ON "SecurityEvents","AccessSessions" TO {runtime};
            GRANT UPDATE ("Revoked") ON "AccessSessions" TO {runtime};
            GRANT UPDATE ("Failures","LockedUntil","Stamp","PasswordHash") ON "Accounts" TO {runtime};
            GRANT SELECT, INSERT ON "Accounts" TO {owner};
            GRANT INSERT ON "SecurityEvents" TO {owner};
            """);
        if (local)
        {
            migration.Sql("""
                GRANT SELECT, INSERT ON "BranchGrants" TO gym_local_setup;
                GRANT UPDATE ("Enabled") ON "BranchGrants" TO gym_local_setup;
                GRANT UPDATE ("Active","OfflineUntil","Stamp","PasswordHash") ON "Accounts" TO gym_local_setup;
                ALTER TABLE "Accounts" ADD CONSTRAINT cache_bound
                    CHECK ("OfflineUntil" <= now() + interval '24 hours');
                """);
            return;
        }
        migration.Sql("""
            GRANT SELECT, INSERT ON "AccessSessions" TO gym_console;
            GRANT SELECT ON "SecurityEvents" TO gym_console;
            GRANT UPDATE ("Revoked") ON "AccessSessions" TO gym_console;
            GRANT INSERT ON "Accounts","BranchGrants","CustomRoles" TO gym_cloud;
            GRANT UPDATE ("Enabled") ON "BranchGrants" TO gym_cloud;
            GRANT UPDATE ("Failures","LockedUntil","Stamp","PasswordHash","Role","CustomId","Active",
                "ProtectedSeed","LastStep","RecoveryHashes","Name","InviteHash","InviteUntil")
                ON "Accounts" TO gym_cloud, gym_console;
            """);
    }
}
