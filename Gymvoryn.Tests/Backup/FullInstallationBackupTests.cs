using Gymvoryn.Backup;

namespace Gymvoryn.Tests.Backup;

public sealed class FullInstallationBackupTests
{
    private static readonly Owner Installation = new(Boundary.Installation, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private static readonly Owner Branch = new(Boundary.Branch, Guid.NewGuid(), Guid.NewGuid(), Guid.Empty);
    private static string[] Categories => FullDatabaseContract.Categories;

    [Fact]
    public void FullContractRequiresInstallationScopePostgres17AndEveryCategory()
    {
        Assert.True(FullDatabaseContract.Covers(new Snapshot(Installation, "1.0", "schema-v1", 17,
            FullDatabaseContract.Format, Categories, ["citext"])));
        Assert.False(FullDatabaseContract.Covers(new Snapshot(Branch, "1.0", "schema-v1", 17,
            FullDatabaseContract.Format, Categories, [])));
        Assert.False(FullDatabaseContract.Covers(new Snapshot(Installation, "1.0", "schema-v1", 16,
            FullDatabaseContract.Format, Categories, [])));
        Assert.False(FullDatabaseContract.Covers(new Snapshot(Installation, "1.0", "schema-v1", 17,
            FullDatabaseContract.Format, Categories[..^1], [])));
        Assert.False(FullDatabaseContract.Covers(new Snapshot(Installation, "1.0", "schema-v1", 17,
            FullDatabaseContract.Format, [.. Categories, Categories[0]], [])));
        Assert.False(FullDatabaseContract.Covers(new Snapshot(Installation, "1.0", "schema-v1", 17,
            "pg-custom-data-v1", Categories, [])));
    }

    [Fact]
    public void FullDumpDescriptionIsInstallationBoundAndDeclaresCanonicalCoverage()
    {
        var tools = new PostgresTools(Path.GetTempPath(), new Dictionary<string, string>(), TimeSpan.FromSeconds(1));
        var endpoint = new PgEndpoint("gym_test", 5432, Path.Combine(Path.GetTempPath(), "unused-pgpass"), false);

        var source = new FullInstallationDump(tools, endpoint, Installation, "1.0", "schema-v3", ["citext"]);

        Assert.True(FullDatabaseContract.Covers(source.Description));
        Assert.Equal(FullDatabaseContract.Format, source.Description.Format);
        Assert.Equal(Categories, source.Description.Categories);
        Assert.Equal(["citext"], source.Description.Extensions);
        Assert.Throws<InvalidDataException>(() => new FullInstallationDump(tools, endpoint, Branch,
            "1.0", "schema-v3"));
        Assert.Throws<InvalidDataException>(() => new FullInstallationDump(tools, endpoint, Installation,
            "1.0", "schema-v3", ["citext", "citext"]));
    }

    [Fact]
    public void ContractCategoryListCannotBeMutatedByCaller()
    {
        var exposed = FullDatabaseContract.Categories;
        exposed[0] = "private_keys";
        Assert.Equal("tenant_configuration", FullDatabaseContract.Categories[0]);
    }
}
