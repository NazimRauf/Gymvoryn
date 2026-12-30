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
    private readonly Guid? binding;
    private readonly Dictionary<string, PanelEvent> events = [];
    private readonly int capacity;
    public SyntheticPanel(int doors, Guid? controller = null, int capacity = 10_000)
    {
        if (doors is not (1 or 2 or 4 or 8)) throw new ArgumentOutOfRangeException(nameof(doors));
        if (controller == Guid.Empty || capacity is < 1 or > 100_000) throw new ArgumentOutOfRangeException();
        binding = controller;
        this.capacity = capacity;
        Readers = Enumerable.Range(1,doors).SelectMany(i => new Reader[] {
            new(i,i*2-1,Direction.In), new(i,i*2,Direction.Out) }).ToArray();
    }
    public void Emit(PanelEvent item, DateTimeOffset received)
    {
        if (!Readers.Any(r => r.Door == item.Door && r.ReaderId == item.Reader)) throw new InvalidDataException();
        lock (history)
        {
            if (binding.HasValue)
            {
                if (item.Controller != binding || string.IsNullOrWhiteSpace(item.EventId) || item.EventId.Length > 80 ||
                    item.User?.Length > 32 || !Enum.IsDefined(item.Signal)) throw new InvalidDataException();
                if (events.TryGetValue(item.EventId, out var previous))
                {
                    if (previous != item) throw new InvalidDataException("Conflicting event identity.");
                    return;
                }
            }
            if (history.Count >= capacity) throw new InvalidOperationException("Panel history full.");
            if (binding.HasValue) events.Add(item.EventId, item);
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
            if (offset > history.Count) throw new InvalidDataException("Panel history gap.");
            return history.Skip((int)offset).Take(limit).ToArray();
        }
    }
}
