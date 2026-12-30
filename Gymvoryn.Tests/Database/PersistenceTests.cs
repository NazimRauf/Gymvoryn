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
        Assert.Equal(local ? 11 : 14, db.Database.GetMigrations().Count());
        Assert.EndsWith(local ? "_IdentityLocal" : "_IdentityCloud", db.Database.GetMigrations().ElementAt(1));
        if (!local) Assert.EndsWith("_Onboarding", db.Database.GetMigrations().ElementAt(2));
        Assert.EndsWith(local ? "_LocalActivation" : "_Activation", db.Database.GetMigrations().SkipLast(local ? 8 : 10).Last());
        Assert.EndsWith(local ? "_LocalSync" : "_CloudSync", db.Database.GetMigrations().ElementAt(local ? 3 : 4));
        if (!local) Assert.EndsWith("_Billing", db.Database.GetMigrations().ElementAt(5));
        Assert.EndsWith(local ? "_LocalLicenses" : "_CloudLicenses", db.Database.GetMigrations().SkipLast(local ? 6 : 7).Last());
        Assert.EndsWith(local ? "_LocalMembers" : "_CloudMembers",db.Database.GetMigrations().SkipLast(local ? 5 : 6).Last());
        Assert.EndsWith(local ? "_LocalMemberships" : "_CloudMemberships",db.Database.GetMigrations().SkipLast(local ? 4 : 5).Last());
        Assert.EndsWith(local ? "_LocalMemberFinance" : "_CloudMemberFinance",db.Database.GetMigrations().SkipLast(local ? 3 : 4).Last());
        Assert.EndsWith(local ? "_LocalBranchFinance" : "_CloudBranchFinance",db.Database.GetMigrations().SkipLast(local ? 2 : 3).Last());
        Assert.EndsWith("Attendance", db.Database.GetMigrations().SkipLast(local ? 1 : 2).Last());
        Assert.EndsWith("AccessJournal", db.Database.GetMigrations().SkipLast(local ? 0 : 1).Last());
        if (!local) Assert.EndsWith("CloudAccessSettings",db.Database.GetMigrations().Last());
        var sql = db.GetService<IMigrator>().GenerateScript();
        Assert.Contains(local ? "__LocalHistory" : "__CloudHistory", sql);
        Assert.Equal(local, sql.Contains("CREATE TABLE public.local_binding"));
        Assert.DoesNotContain("ON DELETE CASCADE", sql);
        Assert.Equal(local ? 23 : 29, sql.Split("FORCE ROW LEVEL SECURITY").Length - 1);
        Assert.Equal(local ? 23 : 29, sql.Split("CREATE POLICY tenant_scope").Length - 1);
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
