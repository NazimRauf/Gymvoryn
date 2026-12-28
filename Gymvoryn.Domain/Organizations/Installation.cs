using Gymvoryn.Domain.Common;

namespace Gymvoryn.Domain.Organizations;

public enum InstallationStatus { Active = 1, Suspended, Revoked }

public sealed class Installation : TenantEntity
{
    private readonly Branch _branch;
    private Installation() => (_branch, Name) = (null!, null!);
    public Guid BranchId { get; private set; }
    public string Name { get; }
    public InstallationStatus Status { get; private set; } = InstallationStatus.Active;
    public bool IsOperational => Status == InstallationStatus.Active && _branch.IsOperational;

    internal Installation(Branch branch, string name) : base(branch.TenantId)
    {
        _branch = branch;
        BranchId = branch.Id;
        Name = GymDetails.Required(name, 100);
    }

    // A new version invalidates proofs bound to an earlier credential generation.
    public void RotateCredential()
    {
        if (!IsOperational)
            throw new BusinessRuleException("installation.inactive");
        MarkUpdated();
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
