namespace Gymvoryn.Devices.Core;

public sealed record AccessWindow(int Day, int Start, int End)
{
    public bool Contains(DateTime time)
    {
        int minute = time.Hour * 60 + time.Minute, day = (int)time.DayOfWeek;
        return Start < End ? day == Day && minute >= Start && minute < End :
            day == Day && minute >= Start || day == (Day+1)%7 && minute < End;
    }
}

public sealed record ControlledDoor(int Number, string Name, string Area, int Entry, int? Exit, bool Attendance);
public sealed record AccessGroup(string Name, string Description, int[] Doors, Guid? Member, string? Package,
    string? Role, DateOnly From, DateOnly Until, bool Enabled, bool Revoked, AccessWindow[] Windows, DateOnly[] Holidays)
{
    public bool Open(DateTime time)
    {
        var day = DateOnly.FromDateTime(time);
        return Enabled && !Revoked && From <= day && day <= Until && !Holidays.Contains(day) &&
            Windows.Any(w => w.Contains(time));
    }
}

public sealed record AccessPlan(Guid Operation, Guid Branch, Guid Installation, Guid Controller,
    int Version, ControlledDoor[] Doors, AccessGroup[] Groups)
{
    public bool Valid(DeviceProfile candidate)
    {
        static bool Text(string? x) => !string.IsNullOrWhiteSpace(x) && x.Length <= 80 && !x.Any(char.IsControl);
        if (!(candidate.Controller || candidate.HikvisionPanel) || new[] { Operation,Branch,Installation,Controller }.Contains(Guid.Empty) ||
            Version < 1 || Doors is not { Length: > 0 and <= 32 } || Groups is not { Length: <= 64 } ||
            Doors.Any(d => d == null || !Text(d.Name) || !Text(d.Area) || d.Number < 1 ||
                d.Number > (candidate.Doors ?? 32)) || Doors.DistinctBy(d=>d.Number).Count()!=Doors.Length) return false;
        var readers = Doors.SelectMany(d=> d.Exit.HasValue ? new[]{d.Entry,d.Exit.Value} : [d.Entry]).ToArray();
        return readers.All(r=>r>=1 && r <= (candidate.Readers ?? 64)) && readers.Distinct().Count()==readers.Length &&
            Groups.All(g=>g!=null && Text(g.Name) && g.Description is { Length: <= 160 } &&
                g.From.Year>=2000 && g.Until.Year<=2100 && g.From<=g.Until &&
                g.Doors is { Length: > 0 and <= 32 } && g.Doors.All(n=>Doors.Any(d=>d.Number==n)) &&
                g.Doors.Distinct().Count()==g.Doors.Length &&
                (g.Member.HasValue?1:0)+(g.Package!=null?1:0)+(g.Role!=null?1:0)==1 &&
                g.Member!=Guid.Empty && (g.Package==null || Text(g.Package)) &&
                (g.Role==null || g.Role is "Trainer" or "Receptionist" or "Manager") &&
                g.Holidays is { Length: <= 366 } && g.Windows is { Length: >0 and <= 64 } &&
                g.Windows.All(w=>w!=null && w.Day is >=0 and <=6 && w.Start is >=0 and <1440 &&
                    w.End is >=0 and <=1440 && w.Start!=w.End)) &&
            Groups.DistinctBy(g=>g.Name,StringComparer.OrdinalIgnoreCase).Count()==Groups.Length;
    }

    public string Evaluate(Guid branch, Guid member, string? package, int number, string area, DateTime time,
        string eligibility)
    {
        if (branch != Branch) return "branch";
        if (!Doors.Any(d=>d.Number==number && d.Area==area)) return "door";
        var applicable = Groups.Where(g=>g.Doors.Contains(number) &&
            (g.Member==member || package!=null && g.Package==package)).ToArray();
        if (applicable.Any(g=>g.Revoked)) return "revoked";
        if (eligibility!="eligible") return eligibility;
        if (!applicable.Any(g=>g.Enabled)) return "group";
        return applicable.Any(g=>g.Open(time)) ? "eligible" : "schedule";
    }
}

public sealed record OfflinePolicy(DeviceScope Scope, int Version, DateTimeOffset Synced, DateTimeOffset Through,
    int RevokedThrough)
{
    public bool Fresh(DeviceScope expected, int minimum, DateTimeOffset now, bool integrityVerified) =>
        integrityVerified && Scope == expected && Version >= minimum && Version > RevokedThrough &&
        Synced <= now && now < Through && now-Synced < TimeSpan.FromHours(1);
}
