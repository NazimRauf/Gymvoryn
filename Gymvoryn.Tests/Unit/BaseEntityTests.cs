using System;
using System.Collections.Generic;
using System.Text;
using Gymvoryn.Domain.Common;
using Xunit;

namespace Gymvoryn.Tests.Unit;

public sealed class BaseEntityTests
{
    private sealed class TestEntity : BaseEntity
    {
        public void UpdateEntity()
        {
            MarkUpdated();
        }
    }

    [Fact]
    public void NewEntity_ShouldHaveValidId()
    {
        var entity = new TestEntity();

        Assert.NotEqual(Guid.Empty, entity.Id);
    }

    [Fact]
    public void NewEntities_ShouldHaveUniqueIds()
    {
        var first = new TestEntity();
        var second = new TestEntity();

        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void NewEntity_ShouldHaveCreationDate()
    {
        var entity = new TestEntity();

        Assert.NotEqual(
            default(DateTimeOffset),
            entity.CreatedAtUtc);
    }

    [Fact]
    public void UpdatedEntity_ShouldHaveUpdateDate()
    {
        var entity = new TestEntity();

        entity.UpdateEntity();

        Assert.NotNull(entity.UpdatedAtUtc);
    }
}
