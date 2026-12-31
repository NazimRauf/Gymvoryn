using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Cloud;

[DbContext(typeof(CloudDbContext))]
[Migration("20270109010001_CloudAppearancePreferences")]
public sealed class CloudAppearancePreferences : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE public.appearance_preferences(
            id uuid NOT NULL DEFAULT gen_random_uuid(),
            tenant uuid NOT NULL,
            scope text NOT NULL CHECK(scope IN ('tenant','branch','account')),
            branch uuid,
            account uuid,
            theme_id varchar(32),
            brand_colors jsonb NOT NULL DEFAULT '{}'::jsonb
                CHECK(jsonb_typeof(brand_colors)='object' AND pg_column_size(brand_colors)<=2048),
            logo_id varchar(16) CHECK(logo_id IS NULL OR logo_id IN ('monogram','mountain','strength')),
            motion_mode varchar(16) CHECK(motion_mode IS NULL OR motion_mode IN ('Disabled','Minimal','Smooth','Premium')),
            version int NOT NULL DEFAULT 1 CHECK(version>0),
            updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY(id),
            CONSTRAINT appearance_preferences_identity UNIQUE NULLS NOT DISTINCT(tenant,scope,branch,account),
            FOREIGN KEY(tenant) REFERENCES public."Tenants"("Id") ON DELETE RESTRICT,
            FOREIGN KEY(tenant,branch) REFERENCES public."Branches"("TenantId","Id") ON DELETE RESTRICT,
            FOREIGN KEY(tenant,account) REFERENCES public."Accounts"("ScopeId","Id") ON DELETE RESTRICT,
            CHECK((scope='tenant' AND branch IS NULL AND account IS NULL) OR
                  (scope='branch' AND branch IS NOT NULL AND account IS NULL) OR
                  (scope='account' AND branch IS NULL AND account IS NOT NULL AND brand_colors='{}'::jsonb)),
            CHECK(logo_id IS NULL OR scope='tenant'),
            CHECK(motion_mode IS NULL OR scope='account'),
            CHECK(theme_id IS NULL OR theme_id IN ('midnight-gold','ocean-blue','emerald-fitness','crimson-power',
                  'royal-purple','cyber-neon','arctic-white','luxury-rose','titanium-gray','sunset-orange','dark','light','system')),
            CHECK(theme_id IS NOT NULL OR brand_colors<>'{}'::jsonb OR logo_id IS NOT NULL OR motion_mode IS NOT NULL)
        );
        CREATE INDEX appearance_preferences_account ON public.appearance_preferences(tenant,account)
            WHERE scope='account';
        CREATE INDEX appearance_preferences_branch ON public.appearance_preferences(tenant,branch)
            WHERE scope='branch';
        ALTER TABLE public.appearance_preferences ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.appearance_preferences FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.appearance_preferences TO gym_cloud
            USING(tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid)
            WITH CHECK(tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid);
        REVOKE ALL ON public.appearance_preferences FROM PUBLIC,gym_cloud,gym_console,gym_platform,gym_report_worker;
        GRANT SELECT,INSERT,UPDATE,DELETE ON public.appearance_preferences TO gym_cloud;

        CREATE TABLE public.platform_appearance_preferences(
            scope uuid NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000'::uuid
                CHECK(scope='00000000-0000-0000-0000-000000000000'::uuid),
            account uuid PRIMARY KEY,
            theme_id varchar(32) CHECK(theme_id IS NULL OR theme_id IN ('midnight-gold','ocean-blue','emerald-fitness','crimson-power',
                'royal-purple','cyber-neon','arctic-white','luxury-rose','titanium-gray','sunset-orange','dark','light','system')),
            motion_mode varchar(16) CHECK(motion_mode IS NULL OR motion_mode IN ('Disabled','Minimal','Smooth','Premium')),
            version int NOT NULL DEFAULT 1 CHECK(version>0),
            updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            FOREIGN KEY(scope,account)
                REFERENCES public."Accounts"("ScopeId","Id") ON DELETE RESTRICT,
            CHECK(theme_id IS NOT NULL OR motion_mode IS NOT NULL)
        );
        ALTER TABLE public.platform_appearance_preferences ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.platform_appearance_preferences FORCE ROW LEVEL SECURITY;
        CREATE POLICY platform_account_scope ON public.platform_appearance_preferences TO gym_console
            USING(account=nullif(current_setting('gym.account_id',true),'')::uuid)
            WITH CHECK(account=nullif(current_setting('gym.account_id',true),'')::uuid);
        REVOKE ALL ON public.platform_appearance_preferences FROM PUBLIC,gym_console,gym_cloud,gym_platform,gym_report_worker;
        GRANT SELECT,INSERT,UPDATE,DELETE ON public.platform_appearance_preferences TO gym_console;
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Preserve appearance settings; restore a reviewed backup to roll back.");
}
