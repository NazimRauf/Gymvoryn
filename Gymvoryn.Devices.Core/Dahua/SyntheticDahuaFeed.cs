using System.Threading.Channels;

namespace Gymvoryn.Devices.Core.Dahua;

public enum DahuaSyntheticCategory { AttendanceTerminal, FaceAccessTerminal, MultiDoorController }
public sealed record DahuaSyntheticIdentity(Guid Device, string Model, string Firmware, Guid Session,
    DahuaSyntheticCategory Category, bool Simulated = true);

/// <summary>Generic Gymvoryn fixtures. These are not Dahua wire protocol messages.</summary>
public sealed class SyntheticDahuaFeed : IDeviceEventSubscriber
{
    private readonly object sync = new();
    private readonly List<Scan> history = [];
    private readonly Channel<bool> wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = false, SingleWriter = false });
    private readonly int capacity;
    private readonly Dictionary<string, Scan> events = [];
    private long rejected;
    public long RejectedCount { get { lock (sync) return rejected; } }
    private bool overflow;

    public DahuaSyntheticIdentity Identity { get; }
    public int BufferedCount { get { lock (sync) return history.Count; } }
    public bool OverflowDetected { get { lock (sync) return overflow; } }

    public SyntheticDahuaFeed(Guid device, SyntheticProfile profile, int capacity = 10_000)
    {
        if (device == Guid.Empty || capacity is < 1 or > 100_000) throw new ArgumentOutOfRangeException(nameof(capacity));
        var (category, model) = profile switch
        {
            SyntheticProfile.DahuaTerminal => (DahuaSyntheticCategory.AttendanceTerminal, "GYMVORYN-SIM-ATTENDANCE"),
            SyntheticProfile.DahuaFaceTerminal => (DahuaSyntheticCategory.FaceAccessTerminal, "GYMVORYN-SIM-FACE-ACCESS"),
            SyntheticProfile.DahuaController => (DahuaSyntheticCategory.MultiDoorController, "GYMVORYN-SIM-CONTROLLER-4D"),
            _ => throw new ArgumentException("A Dahua synthetic profile is required.", nameof(profile))
        };
        this.capacity = capacity;
        Identity = new(device, model, "GYMVORYN-SYNTHETIC-1", Guid.NewGuid(), category);
    }

    public void Emit(Scan observation)
    {
        if (string.IsNullOrWhiteSpace(observation.EventId) || observation.EventId.Length > 128 ||
            string.IsNullOrWhiteSpace(observation.User) || observation.User.Length > 64 ||
            observation.WallTime == default || observation.WallTime.Kind != DateTimeKind.Unspecified ||
            !Enum.IsDefined(observation.Direction) || !Enum.IsDefined(observation.Method) ||
            observation.Door is < 1 or > 4)
            throw new InvalidDataException("Invalid synthetic event.");
        lock (sync)
        {
            if (events.TryGetValue(observation.EventId, out var previous))
            {
                if (previous != observation) throw new InvalidDataException("Conflicting event identity.");
                return;
            }
            if (history.Count >= capacity) { rejected++; overflow = true; throw new InvalidOperationException("Synthetic event buffer overflow requires catch-up."); }
            events.Add(observation.EventId, observation);
            history.Add(observation);
        }
        wake.Writer.TryWrite(true);
    }

    /// <summary>Commits each page before the journal can advance its position.</summary>
    public async Task<int> CatchUp(IPullJournal journal, CancellationToken token)
    {
        var position = await journal.Position(Identity.Device, token);
        int end;
        long failures;
        lock (sync) { end = history.Count; failures = rejected; }
        if (position < 0 || position > end) throw new InvalidDataException("Invalid synthetic journal position.");
        var start = position;
        while (position < end)
        {
            token.ThrowIfCancellationRequested();
            Scan[] page;
            lock (sync) page = history.Skip((int)position).Take(Math.Min(100, end - (int)position)).ToArray();
            await journal.Commit(Identity.Device, position, page, simulated: true, token);
            position += page.Length;
        }
        if (position == end) lock (sync) if (failures == rejected) overflow = false;
        return checked((int)(position - start));
    }

    public async IAsyncEnumerable<Scan> SubscribeAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellation)
    {
        while (await wake.Reader.WaitToReadAsync(cancellation))
            while (wake.Reader.TryRead(out _))
            {
                Scan[] snapshot;
                lock (sync) snapshot = history.ToArray();
                foreach (var item in snapshot) { cancellation.ThrowIfCancellationRequested(); yield return item; }
            }
    }
}
