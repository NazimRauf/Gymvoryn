using Gymvoryn.Application.Interfaces;

namespace Gymvoryn.Infrastructure.Identity;

public sealed record Login(Guid? TenantId, string LoginName, string Password, string? Code);
public sealed record Invite(string LoginName, string Name, string Role, Guid? CustomId = null);
public sealed record Invitation(Guid UserId, string Token);
public sealed record Enrollment(Guid? TenantId, Guid UserId, string Token);
public sealed record Activation(Enrollment Invitation, string Password, string Code);
public sealed record ChangePassword(string Current, string Replacement);
public sealed record RoleInput(string Name, string[] Permissions);
public sealed record Assignment(string Role, Guid? CustomId);
public sealed record Profile(string Name);
public sealed record RecoveryRequest(string Password, string Code);
public sealed record Ticket(string AccessToken, DateTimeOffset ExpiresUtc);
public sealed record Principal(Guid UserId, Guid? TenantId, string Name, string Role, string[] Permissions,
    Guid[] Branches, Guid? InstallationId) : ICurrentUser;

internal sealed class RequestIdentity : ITenantContext, IUserContext, IAuditContext
{
    internal Principal? Principal { get; set; }
    public Guid? TenantId => Principal?.TenantId;
    public ICurrentUser? CurrentUser => Principal;
    public Guid OperationId { get; } = Guid.NewGuid();
    public Guid? ActorId => Principal?.UserId;
    public Guid? InstallationId => Principal?.InstallationId;
}

internal sealed class AuthDenied : Exception;
internal sealed class InvalidInput : Exception;
internal sealed class AccessDenied : Exception;
internal sealed record StoreSettings(bool Local, string? Connection, string? ConsoleConnection,
    string? ReportWorkerConnection = null);
