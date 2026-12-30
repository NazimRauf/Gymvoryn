namespace Gymvoryn.Devices.Core;

public sealed record PanelObservation(DeviceScope Scope, PanelEvent Original, Guid? Member, int Version,
    DateTimeOffset Received, DateTimeOffset? Occurred, string Review, bool AttendanceCandidate, bool Synthetic)
{
    public static PanelObservation Normalize(DeviceScope scope, AccessPlan plan, PanelEvent item, Guid? member,
        TimeZoneInfo zone, DateTimeOffset received)
    {
        if (scope.Device!=plan.Controller || item.Controller!=scope.Device || scope.Installation!=plan.Installation ||
            scope.Branch!=plan.Branch || scope.Tenant==Guid.Empty || !Enum.IsDefined(item.Signal) ||
            string.IsNullOrWhiteSpace(item.EventId) || item.EventId.Length>80 ||
            !item.EventId.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ||
            item.User is { } user && (user.Length is 0 or >32 || !user.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
            throw new InvalidDataException();
        var door=plan.Doors.SingleOrDefault(d=>d.Number==item.Door);
        var valid=door!=null && (door.Entry==item.Reader || door.Exit==item.Reader) &&
            (item.Signal!=AccessSignal.Entry || item.Reader==door.Entry) &&
            (item.Signal!=AccessSignal.Exit || item.Reader==door.Exit);
        DateTimeOffset? utc=item.Wall.Kind==DateTimeKind.Unspecified && item.Wall.Year is >=2000 and <=2100 &&
            !zone.IsInvalidTime(item.Wall) && !zone.IsAmbiguousTime(item.Wall)
            ? TimeZoneInfo.ConvertTimeToUtc(item.Wall,zone) : null;
        var status=!valid?"reader":utc==null?"time":
            item.Signal is AccessSignal.Unknown or AccessSignal.Unsupported?"unsupported":
            item.Signal==AccessSignal.UnknownCredential || member==null && item.Signal is
                AccessSignal.Granted or AccessSignal.Denied or AccessSignal.Entry or AccessSignal.Exit?"unmapped":"recorded";
        return new(scope,item,member,plan.Version,received.ToUniversalTime(),utc,status,
            status=="recorded" && item.Signal==AccessSignal.Entry && door!.Attendance,true);
    }
}

public enum PermissionStep { Pending, Processing, Delivered, Acknowledged, Completed, Failed, Expired,
    Cancelled, Unsupported, UnknownOutcome, Rejected }
public sealed record PermissionProgress(int Desired, int Requested=0, int Acknowledged=0, int Verified=0,
    PermissionStep State=PermissionStep.Pending)
{
    public PermissionProgress Move(int version, PermissionStep step)
    {
        if(version!=Desired || version<=0 || !Enum.IsDefined(step)) throw new InvalidDataException();
        if(State==step) return this;
        return (State,step) switch
        {
            (PermissionStep.Pending,PermissionStep.Processing) => this with {Requested=version,State=step},
            (PermissionStep.Processing,PermissionStep.Delivered) => this with {State=step},
            (PermissionStep.Delivered,PermissionStep.Acknowledged) => this with {Acknowledged=version,State=step},
            (PermissionStep.Acknowledged,PermissionStep.Completed) => this with {Verified=version,State=step},
            (PermissionStep.Pending,PermissionStep.Cancelled or PermissionStep.Unsupported or PermissionStep.Expired) =>
                this with {State=step},
            (PermissionStep.Processing or PermissionStep.Delivered or PermissionStep.Acknowledged,
                PermissionStep.UnknownOutcome or PermissionStep.Failed or PermissionStep.Rejected) => this with {State=step},
            _ => throw new InvalidDataException()
        };
    }
}
