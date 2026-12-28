using Gymvoryn.Domain.Common;

namespace Gymvoryn.Tests.Unit;

public sealed class EntityLifecycleTests
{
    private sealed class Entity(Guid tenantId) : TenantEntity(tenantId)
    {
        public void Update() => MarkUpdated();
    }

    [Fact]
    public void NewTenantEntity_HasUtcCreationTimeAndNoUpdate()
    {
        var entity = new Entity(Guid.NewGuid());

        Assert.Equal(TimeSpan.Zero, entity.CreatedAtUtc.Offset);
        Assert.Null(entity.UpdatedAtUtc);
    }

    [Fact]
    public void Update_PreservesIdentityTenantAndCreationTime()
    {
        var tenantId = Guid.NewGuid();
        var entity = new Entity(tenantId);
        var id = entity.Id;
        var created = entity.CreatedAtUtc;

        entity.Update();

        Assert.Equal(id, entity.Id);
        Assert.Equal(tenantId, entity.TenantId);
        Assert.Equal(created, entity.CreatedAtUtc);
        var updated = Assert.IsType<DateTimeOffset>(entity.UpdatedAtUtc);
        Assert.Equal(TimeSpan.Zero, updated.Offset);
        Assert.True(updated >= created);
    }

    [Fact]
    public void UpdatingOneTenantEntity_LeavesAnotherUnchanged()
    {
        var first = new Entity(Guid.NewGuid());
        var secondTenant = Guid.NewGuid();
        var second = new Entity(secondTenant);

        first.Update();

        Assert.Equal(secondTenant, second.TenantId);
        Assert.Null(second.UpdatedAtUtc);
    }
}
