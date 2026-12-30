namespace Gymvoryn.Devices.Core;

public enum AccessSignal { Unknown, Granted, Denied, Entry, Exit, Opened, Closed, HeldOpen,
    ControllerFailure, ReaderFailure, UnknownCredential, Unsupported }
public enum PanelQuery { Identity, Clock, Inventory, Capabilities, History, PermissionMetadata }
public record PanelStatus(bool Synthetic, DateTimeOffset? LastContact, DateTimeOffset? LastEvent,
    DateTimeOffset? LastPermissionSync, int Errors, string State);
public record PanelEvent(Guid Controller, int Door, int Reader, string EventId, DateTime Wall,
    AccessSignal Signal, string? User = null);
public interface IPanel : IAccessController
{
    IReadOnlyList<PanelQuery> Supported { get; }
    PanelStatus Status { get; }
    IReadOnlyList<PanelEvent> Read(long offset, int limit);
}

public sealed class SyntheticPanel : IPanel
{
    private readonly List<PanelEvent> history = [];
    public IReadOnlyList<Reader> Readers { get; }
    public IReadOnlyList<PanelQuery> Supported => [PanelQuery.Inventory, PanelQuery.History];
    public PanelStatus Status { get; private set; } = new(true,null,null,null,0,"never");
    public SyntheticPanel(int doors)
    {
        if (doors is not (1 or 2 or 4 or 8)) throw new ArgumentOutOfRangeException(nameof(doors));
        Readers = Enumerable.Range(1,doors).SelectMany(i => new Reader[] {
            new(i,i*2-1,Direction.In), new(i,i*2,Direction.Out) }).ToArray();
    }
    public void Emit(PanelEvent item, DateTimeOffset received)
    {
        if (!Readers.Any(r => r.Door == item.Door && r.ReaderId == item.Reader)) throw new InvalidDataException();
        lock (history)
        {
            history.Add(item);
            Status = item.Signal == AccessSignal.ControllerFailure
                ? Status with { Errors = Status.Errors+1, State="offline", LastEvent=received }
                : Status with { LastContact=received, LastEvent=received, State="synthetic",
                    Errors=Status.Errors+(item.Signal == AccessSignal.ReaderFailure ? 1 : 0) };
        }
    }
    public IReadOnlyList<PanelEvent> Read(long offset, int limit)
    {
        if (offset is < 0 or > int.MaxValue || limit is < 1 or > 100) throw new ArgumentOutOfRangeException();
        lock (history)
        {
            if (Status.State == "offline") throw new IOException();
            return history.Skip((int)offset).Take(limit).ToArray();
        }
    }
}
