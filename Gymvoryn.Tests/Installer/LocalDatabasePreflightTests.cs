using Gymvoryn.Infrastructure.Identity;

namespace Gymvoryn.Tests.Installer;

public sealed class LocalDatabasePreflightTests
{
    [Fact]
    public async Task OnlyCompletedEmptyInventoryIsFresh()
    {
        var result = await LocalDatabasePreflight.ClassifyAsync(new FixedInspector(new(false, false, false, false, false, false, false)));

        Assert.Equal(LocalDatabaseClassification.FreshEmpty, result);
    }

    [Theory]
    [InlineData(true, false, false, false, false, false, false)] // even an empty user table is not fresh
    [InlineData(false, true, false, false, false, false, false)] // custom schema
    [InlineData(false, false, true, false, false, false, false)] // routine
    [InlineData(false, false, false, true, false, false, false)] // user type
    [InlineData(false, false, false, false, true, false, false)] // large object data
    [InlineData(false, false, false, false, false, true, false)] // extension state
    [InlineData(false, false, false, false, false, false, true)] // migration history
    public async Task AnyPersistedOrAmbiguousUserStateRequiresExistingDatabasePath(
        bool relations, bool schemas, bool routines, bool types, bool largeObjects,
        bool extensions, bool migrationHistory)
    {
        var result = await LocalDatabasePreflight.ClassifyAsync(
            new FixedInspector(new(relations, schemas, routines, types, largeObjects, extensions, migrationHistory)));

        Assert.Equal(LocalDatabaseClassification.ExistingOrAmbiguous, result);
    }

    [Fact]
    public async Task FailedInspectionDoesNotFallBackToFreshInstallation()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            LocalDatabasePreflight.ClassifyAsync(new FailedInspector()));

        Assert.Contains("catalog unavailable", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CancellationDoesNotProduceFreshClassification()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => LocalDatabasePreflight.ClassifyAsync(
            new FixedInspector(new(false, false, false, false, false, false, false)), cancelled.Token));
    }

    [Fact]
    public void DatabaseInspectorRequiresTheDedicatedMigrationIdentity()
    {
        Assert.Throws<InvalidOperationException>(() => new NpgsqlLocalDatabaseInspector(
            "Host=localhost;Database=synthetic;Username=gym_local;Password=not-used"));
    }

    private sealed class FixedInspector(LocalDatabaseInventory inventory) : ILocalDatabaseInspector
    {
        public Task<LocalDatabaseInventory> InspectAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(inventory);
        }
    }

    private sealed class FailedInspector : ILocalDatabaseInspector
    {
        public Task<LocalDatabaseInventory> InspectAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<LocalDatabaseInventory>(new InvalidOperationException("catalog unavailable"));
    }
}
