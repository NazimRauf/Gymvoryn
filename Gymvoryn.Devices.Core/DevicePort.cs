namespace Gymvoryn.Devices.Core;

public enum LinkState { NotConfigured, Connecting, Connected, Disconnected, Reconnecting, AuthenticationFailed, Unsupported, Faulted, Disabled }
public enum DeviceAction { Connect, Disconnect, Health, Information, History, Subscribe, Users, Register, Update, Remove, SetTime, Enroll }
public enum DeviceResult { Ok, AuthenticationFailed, Unsupported, Offline, Timeout, Failed, Invalid }
public enum Direction { In, Out }
public sealed record Scan(string EventId, string User, DateTime WallTime, Direction Direction, int? Door = null, Verification Method = Verification.Unknown);
public sealed record DeviceRequest(DeviceAction Action, long Offset = 0, int Limit = 100);
public sealed record DeviceReply(DeviceResult Result, bool Simulated, string? Model = null, IReadOnlyList<Scan>? Events = null);

public interface IDevicePort
{
    LinkState State { get; }
    IReadOnlyList<DeviceAction> Capabilities { get; }
    Task<DeviceReply> ExecuteAsync(DeviceRequest request, CancellationToken cancellation);
}

public abstract class UnavailablePort : IDevicePort
{
    public LinkState State => LinkState.Unsupported;
    public IReadOnlyList<DeviceAction> Capabilities => [];
    public Task<DeviceReply> ExecuteAsync(DeviceRequest request, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        return Task.FromResult(new DeviceReply(DeviceResult.Unsupported, false));
    }
}

public sealed class DeviceSimulator : IDevicePort
{
    private readonly List<Scan> history = [];
    public LinkState State { get; private set; } = LinkState.Disconnected;
    public SyntheticProfile Profile { get; init; }
    public int Doors => Profile switch
    {
        SyntheticProfile.ZkController => 1,
        SyntheticProfile.HikvisionController => 2,
        SyntheticProfile.DahuaController => 4,
        _ => 0
    };
    public string SyntheticModel => Profile switch
    {
        SyntheticProfile.DahuaTerminal => "Gymvoryn simulator DahuaTerminal synthetic attendance terminal",
        SyntheticProfile.DahuaFaceTerminal => "Gymvoryn simulator DahuaFaceTerminal synthetic face access terminal",
        SyntheticProfile.DahuaController => "Gymvoryn simulator DahuaController synthetic multi-door controller",
        _ => $"Gymvoryn simulator {Profile}"
    };
    public bool AuthenticationAccepted { get; set; } = true;
    public bool Reachable { get; set; } = true;
    public bool FailNext { get; set; }
    public TimeSpan Delay { get; set; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(5);
    public IReadOnlyList<DeviceAction> Capabilities => [DeviceAction.Connect, DeviceAction.Disconnect,
        DeviceAction.Health, DeviceAction.Information, DeviceAction.History];

    public void Restart() => State = LinkState.Disconnected;
    public void Emit(Scan scan) { if (scan.Door is int door && (door < 1 || door > Doors)) throw new ArgumentOutOfRangeException(nameof(scan));
        lock (history) history.Add(scan); }

    public async Task<DeviceReply> ExecuteAsync(DeviceRequest request, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!Capabilities.Contains(request.Action)) return new(DeviceResult.Unsupported, true);
        if (request.Offset is < 0 or > int.MaxValue || request.Limit is < 1 or > 250)
            return new(DeviceResult.Invalid, true);
        if (request.Action == DeviceAction.Disconnect)
        {
            Restart();
            return new(DeviceResult.Ok, true);
        }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(Timeout);
        try { await Task.Delay(Delay, deadline.Token); }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            State = LinkState.Faulted;
            return new(DeviceResult.Timeout, true);
        }
        if (!Reachable || request.Action != DeviceAction.Connect && State != LinkState.Connected)
        {
            Restart();
            return new(DeviceResult.Offline, true);
        }
        if (!AuthenticationAccepted)
        {
            State = LinkState.AuthenticationFailed;
            return new(DeviceResult.AuthenticationFailed, true);
        }
        if (FailNext)
        {
            FailNext = false;
            State = LinkState.Faulted;
            return new(DeviceResult.Failed, true);
        }
        State = LinkState.Connected;
        if (request.Action == DeviceAction.History)
            lock (history) return new(DeviceResult.Ok, true, Events: history.Skip((int)request.Offset).Take(request.Limit).ToArray());
        return new(DeviceResult.Ok, true, SyntheticModel);
    }
}

public sealed record DeviceScope(Guid Tenant, Guid Branch, Guid Installation, Guid Device)
{
    public bool Valid => Tenant != Guid.Empty && Branch != Guid.Empty && Installation != Guid.Empty && Device != Guid.Empty;
}

public enum Review { Resolved, UnknownUser, InvalidTime, InvalidEvent }
public sealed record AttendanceObservation(DeviceScope Scope, Scan Original, DateTimeOffset ReceivedUtc,
    DateTimeOffset? EventUtc, DateOnly? BusinessDate, Guid? Member, Review Status, bool Simulated)
{
    public static AttendanceObservation Normalize(DeviceScope scope, Scan scan, DateTimeOffset received,
        TimeZoneInfo deviceZone, TimeZoneInfo branchZone, Guid? member, bool simulated)
    {
        if (!scope.Valid) throw new ArgumentException("Missing device binding.");
        var wall = scan.WallTime;
        var status = Review.Resolved;
        DateTimeOffset? utc = null;
        if (string.IsNullOrWhiteSpace(scan.EventId) || scan.EventId.Length > 128 ||
            string.IsNullOrWhiteSpace(scan.User) || scan.User.Length > 64 || !Enum.IsDefined(scan.Direction) || !Enum.IsDefined(scan.Method) || scan.Door is <= 0)
            status = Review.InvalidEvent;
        else if (wall.Kind != DateTimeKind.Unspecified || wall == default ||
            deviceZone.IsInvalidTime(wall) || deviceZone.IsAmbiguousTime(wall))
            status = Review.InvalidTime;
        else
        {
            utc = TimeZoneInfo.ConvertTimeToUtc(wall, deviceZone);
            if (member is null || member == Guid.Empty) status = Review.UnknownUser;
        }
        DateOnly? day = utc.HasValue ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc.Value, branchZone).DateTime) : null;
        return new(scope, scan, received.ToUniversalTime(), utc, day, member, status, simulated);
    }
}
