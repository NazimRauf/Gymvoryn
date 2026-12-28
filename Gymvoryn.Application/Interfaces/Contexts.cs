namespace Gymvoryn.Application.Interfaces;

// Supplied by trusted host adapters only after credential validation.
public interface ITenantContext
{
    Guid? TenantId { get; }
}

public interface ICurrentUser
{
    Guid UserId { get; }
}

public interface IUserContext
{
    ICurrentUser? CurrentUser { get; }
}

public interface IAuditContext
{
    Guid OperationId { get; }
    Guid? ActorId { get; }
    Guid? InstallationId { get; }
}

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
