using Gymvoryn.Domain.Common;

namespace Gymvoryn.Domain.Organizations;

public enum InstallationStatus { Active = 1, Suspended, Revoked }

public sealed class Installation : TenantEntity
{
    private readonly Branch _branch;
    public Guid BranchId => _branch.Id;
    public string Name { get; }
    public InstallationStatus Status { get; private set; } = InstallationStatus.Active;
    public bool IsOperational => Status == InstallationStatus.Active && _branch.IsOperational;

    internal Installation(Branch branch, string name) : base(branch.TenantId)
    {
        _branch = branch;
        Name = GymDetails.Required(name, 100);
    }

    public void Suspend() => Transition(InstallationStatus.Active, InstallationStatus.Suspended);
    public void Reactivate() => Transition(InstallationStatus.Suspended, InstallationStatus.Active);

    public void Revoke()
    {
        if (Status is not (InstallationStatus.Active or InstallationStatus.Suspended))
            throw new BusinessRuleException("installation.invalid_transition");
        Status = InstallationStatus.Revoked;
        MarkUpdated();
    }

    private void Transition(InstallationStatus from, InstallationStatus to)
    {
        if (!_branch.IsOperational || Status != from)
            throw new BusinessRuleException("installation.invalid_transition");
        Status = to;
        MarkUpdated();
    }
}
