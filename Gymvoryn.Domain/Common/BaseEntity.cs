
namespace Gymvoryn.Domain.Common;

public abstract class BaseEntity
{
    public Guid Id { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    public long Version { get; private set; } = 1;

    protected BaseEntity()
    {
        Id = Guid.NewGuid();
        CreatedAtUtc = DateTimeOffset.UtcNow;
    }

    protected void MarkUpdated()
    {
        Version = checked(Version + 1);
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }
}
