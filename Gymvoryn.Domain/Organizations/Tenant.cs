using Gymvoryn.Domain.Common;

namespace Gymvoryn.Domain.Organizations;

public enum TenantStatus { Active = 1, Suspended, Closed }

public sealed class Tenant : BaseEntity
{
    public string Code { get; }
    public GymDetails Details { get; private set; }
    public TenantStatus Status { get; private set; } = TenantStatus.Active;

    private Tenant() => (Code, Details) = (null!, null!);

    public Tenant(string code, GymDetails details)
    {
        var text = GymDetails.Required(code, 32);
        if (!char.IsAsciiLetterOrDigit(text[0]) || !char.IsAsciiLetterOrDigit(text[^1]) ||
            text.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new BusinessRuleException("tenant.invalid_code");

        Code = text.ToUpperInvariant();
        Details = details ?? throw new ArgumentNullException(nameof(details));
    }

    public void UpdateDetails(GymDetails details)
    {
        RequireActive();
        Details = details ?? throw new ArgumentNullException(nameof(details));
        MarkUpdated();
    }

    public Branch OpenBranch(string name, string address, string? code = null)
    {
        RequireActive();
        return new Branch(this, name, address, code);
    }

    public void Suspend() => Transition(TenantStatus.Active, TenantStatus.Suspended);
    public void Reactivate() => Transition(TenantStatus.Suspended, TenantStatus.Active);

    public void Close()
    {
        if (Status is not (TenantStatus.Active or TenantStatus.Suspended))
            throw new BusinessRuleException("tenant.invalid_transition");
        Status = TenantStatus.Closed;
        MarkUpdated();
    }

    private void Transition(TenantStatus from, TenantStatus to)
    {
        if (Status != from)
            throw new BusinessRuleException("tenant.invalid_transition");
        Status = to;
        MarkUpdated();
    }

    internal void RequireActive()
    {
        if (Status != TenantStatus.Active)
            throw new BusinessRuleException("tenant.inactive");
    }
}
