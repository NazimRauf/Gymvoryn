using Gymvoryn.Application.Exceptions;
using Gymvoryn.Domain.Organizations;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Gymvoryn.Tests.Database;

public sealed class PersistenceTests
{
    [Fact]
    public void BranchCodesNormalizeAndDefaultToOfflineUniqueValues()
    {
        var gym = new Tenant("Gym", new GymDetails("Name", "user@example.org"));
        Assert.Equal("DESK-1", gym.OpenBranch("Name", "Address", " desk-1 ").Code);
        Assert.NotEqual(gym.OpenBranch("Name", "Address").Code, gym.OpenBranch("Name", "Address").Code);
        Assert.Throws<Domain.Common.BusinessRuleException>(() => gym.OpenBranch("Name", "Address", "bad code"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ModelsAndSecurityScriptsAreConsistent(bool local)
    {
        using GymContext db = local ? new LocalFactory().CreateDbContext([]) : new CloudFactory().CreateDbContext([]);
        Assert.False(db.Database.HasPendingModelChanges());
        var migrations = db.Database.GetMigrations().ToArray();
        Assert.Equal(local ? 13 : 20, migrations.Length);
        Assert.EndsWith(local ? "_IdentityLocal" : "_IdentityCloud", migrations[1]);
        if (!local) Assert.EndsWith("_Onboarding", migrations[2]);
        Assert.EndsWith(local ? "_LocalActivation" : "_Activation", migrations[local ? 2 : 3]);
        Assert.EndsWith(local ? "_LocalSync" : "_CloudSync", migrations[local ? 3 : 4]);
        if (!local) Assert.EndsWith("_Billing", migrations[5]);
        Assert.EndsWith(local ? "_LocalLicenses" : "_CloudLicenses", migrations[local ? 4 : 6]);
        Assert.EndsWith(local ? "_LocalMembers" : "_CloudMembers", migrations[local ? 5 : 7]);
        Assert.EndsWith(local ? "_LocalMemberships" : "_CloudMemberships", migrations[local ? 6 : 8]);
        Assert.EndsWith(local ? "_LocalMemberFinance" : "_CloudMemberFinance", migrations[local ? 7 : 9]);
        Assert.EndsWith(local ? "_LocalBranchFinance" : "_CloudBranchFinance", migrations[local ? 8 : 10]);
        Assert.EndsWith("Attendance", migrations[local ? 9 : 11]);
        Assert.EndsWith("AccessJournal", migrations[local ? 10 : 12]);
        if (!local)
        {
            Assert.EndsWith("CloudAccessSettings", migrations[13]);
            Assert.EndsWith("CloudSavedReports", migrations[14]);
            Assert.EndsWith("CloudSavedReportPdfFormat", migrations[15]);
            Assert.EndsWith("CloudScheduledReportExecution", migrations[16]);
            Assert.EndsWith("CloudReportWorkerRole", migrations[17]);
            Assert.EndsWith("CloudBranchTimeZones", migrations[18]);
            Assert.EndsWith("CloudAppearancePreferences", migrations[19]);
            Assert.DoesNotContain(migrations, x => x.Contains("_Local", StringComparison.Ordinal));
        }
        var sql = db.GetService<IMigrator>().GenerateScript();
        if (!local)
        {
            Assert.Contains("CHECK(output_format IN ('csv','xlsx','pdf'))", sql);
            Assert.Contains("report_runs_output_format_check", sql);
        }
        Assert.Contains(local ? "__LocalHistory" : "__CloudHistory", sql);
        Assert.Equal(local, sql.Contains("CREATE TABLE public.local_binding"));
        Assert.DoesNotContain("ON DELETE CASCADE", sql);
        if (!local)
        {
            Assert.Contains("CREATE TABLE public.report_preferences", sql);
            Assert.Contains("CREATE TABLE public.report_schedules", sql);
            Assert.Contains("CREATE TABLE public.report_runs", sql);
            Assert.Contains("REFERENCES public.report_schedules(tenant,id,report_id,account) ON DELETE RESTRICT", sql);
            Assert.Contains("REFERENCES public.report_preferences(tenant,id,account) ON DELETE RESTRICT", sql);
            Assert.Contains("GRANT SELECT,INSERT,UPDATE ON public.report_preferences TO gym_cloud;", sql);
            Assert.Contains("GRANT SELECT,INSERT,UPDATE ON public.report_schedules TO gym_cloud;", sql);
            Assert.Contains("GRANT SELECT,INSERT,UPDATE ON public.report_runs TO gym_cloud;", sql);
            Assert.Contains("CREATE INDEX report_runs_retry_due", sql);
            Assert.Contains("CREATE INDEX report_runs_report_owner", sql);
            Assert.Contains("protected_content bytea", sql);
            Assert.Contains("parameters jsonb NOT NULL DEFAULT '{}'::jsonb", sql);
            Assert.Contains("UNIQUE(tenant,schedule_id,due_at)", sql);
            Assert.Contains("ALTER POLICY tenant_scope ON public.\"Accounts\" TO gym_cloud,gym_report_worker", sql);
            Assert.Contains("GRANT SELECT (\"ScopeId\",\"Id\",\"Active\",\"LockedUntil\",\"Role\",\"CustomId\") ON public.\"Accounts\" TO gym_report_worker", sql);
            Assert.Contains("GRANT SELECT,INSERT,UPDATE ON public.report_runs TO gym_report_worker", sql);
            Assert.DoesNotContain("GRANT SELECT ON public.\"Accounts\" TO gym_report_worker", sql);
            Assert.Contains("rolbypassrls AND NOT rolcreaterole AND NOT rolcreatedb", sql);
            Assert.Contains("GRANT SELECT (\"Id\",\"TenantId\",\"Status\",\"Name\",time_zone_id) ON public.\"Branches\" TO gym_report_worker", sql);
            Assert.Contains("CREATE TABLE public.appearance_preferences",sql);
            Assert.Contains("ALTER TABLE public.appearance_preferences FORCE ROW LEVEL SECURITY",sql);
            Assert.Contains("CREATE TABLE public.platform_appearance_preferences",sql);
            Assert.Contains("ALTER TABLE public.platform_appearance_preferences FORCE ROW LEVEL SECURITY",sql);
            Assert.Contains("current_setting('gym.account_id',true)",sql);
        }
        else
        {
            Assert.EndsWith("LocalBranchTimeZones", migrations[11]);
            Assert.EndsWith("LocalBackupReadAccess", migrations[12]);
            Assert.DoesNotContain("public.report_preferences", sql);
            Assert.DoesNotContain("public.report_schedules", sql);
            Assert.DoesNotContain("public.report_runs", sql);
            Assert.Contains("CREATE POLICY gym_backup_reader_full_read", sql);
            Assert.Contains("TO gym_backup_reader USING (true)", sql);
            Assert.Contains("GRANT SELECT ON TABLE public.", sql);
            Assert.DoesNotContain("TO gym_local USING (true)", sql);
            Assert.Contains("large object read coverage is incomplete", sql);
        }
        Assert.Equal(local ? 23 : 34, sql.Split("FORCE ROW LEVEL SECURITY").Length - 1);
        Assert.Equal(local ? 23 : 33, sql.Split("CREATE POLICY tenant_scope").Length - 1);
        Assert.Contains(local ? "GRANT USAGE ON SCHEMA public TO gym_local_setup;" :
            "GRANT USAGE ON SCHEMA public TO gym_console;", sql);
        Assert.Contains("WITH CHECK", sql);
        Assert.DoesNotContain("GRANT DELETE", sql);
        Assert.True(db.Model.FindEntityType(typeof(Branch))!.FindProperty("Version")!.IsConcurrencyToken);
        await Assert.ThrowsAsync<MissingTenantException>(() => db.SaveChangesAsync());
        await Assert.ThrowsAsync<MissingTenantException>(() => db.ExecuteAsync(_ => Task.CompletedTask));
    }

    [Fact]
    public void RuntimeDiRefusesControlPlaneAndMigratorCredentials()
    {
        using var cloud = new ServiceCollection().AddCloudStore("Host=localhost;Username=gym_platform")
            .BuildServiceProvider();
        using var local = new ServiceCollection().AddLocalStore("Host=localhost;Username=gym_migrator")
            .BuildServiceProvider();
        Assert.Throws<InvalidOperationException>(() => cloud.GetRequiredService<CloudDbContext>());
        Assert.Throws<InvalidOperationException>(() => local.GetRequiredService<LocalDbContext>());
    }

    [Theory]
    [InlineData("Host=server.invalid;SSL Mode=Prefer")]
    [InlineData("Host=localhost;No Reset On Close=true")]
    [InlineData("Host=localhost;Include Error Detail=true")]
    [InlineData("Host=localhost;Options=-c gym.tenant_id=x")]
    public void RejectsUnsafeConnectionOptions(string connection) =>
        Assert.Throws<InvalidOperationException>(() =>
            StoreOptions.Configure(new DbContextOptionsBuilder<CloudDbContext>(), connection, false));
}
