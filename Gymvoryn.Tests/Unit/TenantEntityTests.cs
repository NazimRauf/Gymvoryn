using System;
using System.Collections.Generic;
using System.Text;

using Gymvoryn.Domain.Common;
using Xunit;

namespace Gymvoryn.Tests.Unit;

public sealed class TenantEntityTests
{
    private sealed class TestTenantEntity : TenantEntity
    {
        public TestTenantEntity(Guid tenantId)
            : base(tenantId)
        {
        }
    }

    [Fact]
    public void TenantEntity_ShouldStoreTenantId()
    {
        var tenantId = Guid.NewGuid();

        var entity = new TestTenantEntity(tenantId);

        Assert.Equal(tenantId, entity.TenantId);
    }

    [Fact]
    public void TenantEntity_ShouldRejectEmptyTenantId()
    {
        Assert.Throws<ArgumentException>(
            () => new TestTenantEntity(Guid.Empty));
    }
}
