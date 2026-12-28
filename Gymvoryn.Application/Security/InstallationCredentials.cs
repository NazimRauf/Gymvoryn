using Gymvoryn.Domain.Organizations;

namespace Gymvoryn.Application.Security;

public sealed record InstallationProof(Guid InstallationId, Guid TenantId, Guid BranchId,
    long CredentialVersion, DateTimeOffset ExpiresUtc)
{
    public bool Matches(Installation installation, DateTimeOffset now) =>
        installation.IsOperational && installation.Id == InstallationId &&
        installation.TenantId == TenantId && installation.BranchId == BranchId &&
        installation.Version == CredentialVersion && now < ExpiresUtc;
}

// Only a trusted credential verifier may supply a proof. No default implementation.
public interface IInstallationVerifier
{
    Task<InstallationProof?> VerifyAsync(CancellationToken ct);
}
