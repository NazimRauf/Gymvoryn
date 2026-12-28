namespace Gymvoryn.Infrastructure.Persistence;

public interface IScopedRecord
{
    Guid TenantId { get; }
}

public enum DeliveryState { Pending = 1, Processing, Failed, Acknowledged }
public enum ResourceKind { Tenant = 1, Branch, Installation }
public enum AuditAction { Created = 1, Updated, Suspended, Revoked, AccessDenied }
public enum AuditOutcome { Allowed = 1, Denied, Failed }

public abstract class Message : IScopedRecord
{
    public required Guid TenantId { get; init; }
    public required Guid OperationId { get; init; }
    public required Guid EntityId { get; init; }
    public required ResourceKind Kind { get; init; }
    public required Guid OriginInstallationId { get; init; }
    public required long EntityVersion { get; init; }
    public long? CloudRevision { get; init; }
    public int SchemaVersion { get; init; } = 1;
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public DeliveryState State { get; set; } = DeliveryState.Pending;
    public int Attempts { get; set; }
    public DateTimeOffset? RetryAtUtc { get; set; }
    public DateTimeOffset? AcknowledgedAtUtc { get; set; }
}

public sealed class OutboxMessage : Message;
public sealed class InboxMessage : Message;

public sealed class SyncCheckpoint : IScopedRecord
{
    public required Guid TenantId { get; init; }
    public required Guid InstallationId { get; init; }
    public long CloudRevision { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AuditEvent : IScopedRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid TenantId { get; init; }
    public required Guid ActorId { get; init; }
    public required Guid CorrelationId { get; init; }
    public required Guid EntityId { get; init; }
    public required ResourceKind Kind { get; init; }
    public required AuditAction Action { get; init; }
    public required AuditOutcome Outcome { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}
