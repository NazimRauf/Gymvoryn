using Gymvoryn.Domain.Common;

namespace Gymvoryn.Domain.Organizations;

public enum BranchStatus { Active = 1, Suspended, Closed }

public sealed class Branch : TenantEntity
{
    private readonly Tenant _tenant;
    public string Name { get; }
    public string Address { get; }
    public BranchStatus Status { get; private set; } = BranchStatus.Active;
    public bool IsOperational => Status == BranchStatus.Active && _tenant.Status == TenantStatus.Active;

    internal Branch(Tenant tenant, string name, string address) : base(tenant.Id)
    {
        _tenant = tenant;
        Name = GymDetails.Required(name, 150);
        Address = GymDetails.Required(address, 300);
    }

    public Installation RegisterInstallation(string name)
    {
        if (!IsOperational)
            throw new BusinessRuleException("branch.inactive");
        return new Installation(this, name);
    }

    public void Suspend() => Transition(BranchStatus.Active, BranchStatus.Suspended);
    public void Reactivate() => Transition(BranchStatus.Suspended, BranchStatus.Active);

    public void Close()
    {
        _tenant.RequireActive();
        if (Status is not (BranchStatus.Active or BranchStatus.Suspended))
            throw new BusinessRuleException("branch.invalid_transition");
        Status = BranchStatus.Closed;
        MarkUpdated();
    }

    private void Transition(BranchStatus from, BranchStatus to)
    {
        _tenant.RequireActive();
        if (Status != from)
            throw new BusinessRuleException("branch.invalid_transition");
        Status = to;
        MarkUpdated();
    }
}
