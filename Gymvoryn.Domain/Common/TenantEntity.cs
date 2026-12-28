using System;
using System.Collections.Generic;
using System.Text;


namespace Gymvoryn.Domain.Common;

public abstract class TenantEntity : BaseEntity
{
    public Guid TenantId { get; private set; }

    protected TenantEntity()
    {
        // Required for EF Core materialization.
    }

    protected TenantEntity(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException(
                "Tenant ID cannot be empty.",
                nameof(tenantId));
        }

        TenantId = tenantId;
    }
}

