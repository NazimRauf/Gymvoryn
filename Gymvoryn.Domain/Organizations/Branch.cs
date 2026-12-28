using Gymvoryn.Domain.Common;

namespace Gymvoryn.Domain.Organizations;

public enum BranchStatus { Active = 1, Suspended, Closed }

public sealed class Branch : TenantEntity
{
    private readonly Tenant _tenant;
    private Branch() => (_tenant, Name, Address, Code) = (null!, null!, null!, null!);
    public string Code { get; }
    public string Name { get; private set; }
    public string Address { get; private set; }
    public BranchStatus Status { get; private set; } = BranchStatus.Active;
    public bool IsOperational => Status == BranchStatus.Active && _tenant.Status == TenantStatus.Active;

    internal Branch(Tenant tenant, string name, string address, string? code) : base(tenant.Id)
    {
        _tenant = tenant;
        var text = code is null ? Id.ToString("N") : GymDetails.Required(code, 32);
        if (!char.IsAsciiLetterOrDigit(text[0]) || !char.IsAsciiLetterOrDigit(text[^1]) ||
            text.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new BusinessRuleException("branch.invalid_code");
        Code = text.ToUpperInvariant();
        Name = GymDetails.Required(name, 150);
        Address = GymDetails.Required(address, 300);
    }

    public void UpdateDetails(string name, string address)
    {
        if (!IsOperational)
            throw new BusinessRuleException("branch.inactive");
        var nextName = GymDetails.Required(name, 150);
        var nextAddress = GymDetails.Required(address, 300);
        Name = nextName;
        Address = nextAddress;
        MarkUpdated();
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
