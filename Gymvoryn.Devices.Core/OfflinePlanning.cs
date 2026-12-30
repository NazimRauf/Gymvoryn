namespace Gymvoryn.Devices.Core;

public enum DeviceEvidence { Unknown, ManufacturerDocumented, SyntheticOnly, Unsupported, HardwareVerificationPending, Verified }
public enum DeviceAbility
{
    Standalone, HostDependent, WithoutInternet, WithoutBrowser, WithoutLocalService, WithoutComputer,
    LocalFingerprint, LocalFace, LocalCard, LocalPin, LocalAttendance, LocalAuthorization,
    DailyIntervals, Weekly, Overnight, Holidays, UserSchedules, ScheduleGroups, ValidityDates,
    LocalExpiry, LocalVisitLimits, ClockConfiguration, EventBuffer, HistoryRetrieval, AutomaticRetrieval,
    PermissionReadback, UserCapacity, ScheduleCapacity, EventCapacity, PhysicalEnrollment, PhysicalDeployment
}

public static class CapabilityMatrix
{
    public static IReadOnlyDictionary<string,string> For(DeviceProfile profile)
    {
        var evidence=Enum.GetValues<DeviceAbility>().ToDictionary(k=>k,_=>DeviceEvidence.Unknown);
        evidence[DeviceAbility.PhysicalEnrollment]=DeviceEvidence.HardwareVerificationPending;
        evidence[DeviceAbility.PhysicalDeployment]=DeviceEvidence.HardwareVerificationPending;
        if(profile is {Vendor:"Dahua",Model:"ASA1222E",EvidenceModel:"ASA1222E",Source:not null})
            foreach(var key in new[]{DeviceAbility.Standalone,DeviceAbility.LocalAttendance,DeviceAbility.EventCapacity})
                evidence[key]=DeviceEvidence.ManufacturerDocumented;
        return evidence.ToDictionary(x=>x.Key.ToString(),x=>x.Value.ToString());
    }
}

public sealed record ClockSample(string Zone,DateTimeOffset DeviceUtc,DateTimeOffset Checked,TimeSpan Drift,bool Rollback)
{
    public static ClockSample Observe(string zone,DateTime wall,DateTimeOffset received,ClockSample? previous=null)
    {
        var tz=TimeZoneInfo.FindSystemTimeZoneById(zone);
        if(wall.Kind!=DateTimeKind.Unspecified || tz.IsInvalidTime(wall) || tz.IsAmbiguousTime(wall) ||
            previous!=null && (previous.Zone!=zone || received<previous.Checked)) throw new InvalidDataException();
        DateTimeOffset utc=TimeZoneInfo.ConvertTimeToUtc(wall,tz);
        return new(zone,utc,received.ToUniversalTime(),utc-received,previous!=null && utc<previous.DeviceUtc);
    }
    public bool Fresh(DateTimeOffset now,TimeSpan age,TimeSpan tolerance) =>
        !Rollback && now>=Checked && now-Checked<=age && Drift.Duration()<=tolerance;
}

public enum DeploymentState { Unknown, Pending, Failed, Partial, RevocationPending, ReconciliationRequired,
    Stale, Expired, ReadBack, Synthetic }
public sealed record OfflineState(int Desired,int? Applied,int? Verified,DateTimeOffset? Deployed,
    DateTimeOffset? Readback,DateTimeOffset? Contact,DateTimeOffset? ValidUntil,ClockSample? Clock,
    bool Revocation=false,bool Changed=false,bool Synthetic=false,bool Failed=false,bool Partial=false)
{
    public DeploymentState Assess(DateTimeOffset now,TimeSpan age,TimeSpan tolerance)
    {
        if(Synthetic) return DeploymentState.Synthetic;
        if(Revocation) return DeploymentState.RevocationPending;
        if(Failed) return DeploymentState.Failed;
        if(Partial) return DeploymentState.Partial;
        if(ValidUntil<=now) return DeploymentState.Expired;
        if(Changed || Applied!=Desired && Applied!=null) return DeploymentState.ReconciliationRequired;
        if(Applied==null) return Desired>0?DeploymentState.Pending:DeploymentState.Unknown;
        if(Desired<=0 || Verified!=Desired || ValidUntil==null || Deployed==null || Readback==null ||
            Contact==null || Readback<Deployed || Contact<Readback || Contact>now) return DeploymentState.Unknown;
        return now-Contact>age || now-Readback>age || Clock?.Fresh(now,age,tolerance)!=true
            ? DeploymentState.Stale : DeploymentState.ReadBack;
    }
}

// Only explicit synthetic budgets are accepted. No physical adapter consumes this result.
public sealed record FixtureBudget(int Users,int Doors,int Readers,int Groups,int Slots,int IntervalsPerDay,
    bool Weekly,bool Overnight,bool Holidays,bool Validity,bool Expiry,bool VisitLimits);
public sealed record PermissionPlan(int Revision,DateTimeOffset Until,string[] Blockers)
{
    public bool PhysicalDeployment => false;
    public static PermissionPlan Compile(DeviceProfile profile,AccessPlan plan,int users,DateTimeOffset now,
        DateTimeOffset expiry,TimeSpan horizon,bool visits,FixtureBudget? fixture=null)
    {
        if(horizon<=TimeSpan.Zero || horizon>TimeSpan.FromDays(366)) throw new InvalidDataException();
        var until=expiry<now+horizon?expiry:now+horizon;
        var reasons=new List<string>();
        if(!plan.Valid(profile) || users<1 || until<=now) reasons.Add("invalid_policy");
        if(fixture==null) reasons.Add("unverified_contract_and_capacity");
        else if(reasons.Count==0)
        {
            var slots=plan.Slots??[];
            var windows=plan.Groups.SelectMany(g=>g.Windows)
                .Concat(slots.SelectMany(s=>s.Days.Select(day=>new AccessWindow(day,s.Start,s.End)))).ToArray();
            if(users>fixture.Users || plan.Doors.Any(d=>d.Number>fixture.Doors || d.Entry>fixture.Readers ||
                d.Exit>fixture.Readers)) reasons.Add("identity_or_topology_capacity");
            if(plan.Groups.Length>fixture.Groups || slots.Length>fixture.Slots ||
                Enumerable.Range(0,7).Any(day=>windows.Count(w=>w.Day==day ||
                    w.Start>w.End && w.End>0 && (w.Day+1)%7==day)>fixture.IntervalsPerDay)) reasons.Add("schedule_capacity");
            if(!fixture.Weekly || !fixture.Overnight && windows.Any(w=>w.Start>w.End) ||
                !fixture.Holidays && (slots.Any(s=>s.Holidays.Length>0) || plan.Groups.Any(g=>g.Holidays.Length>0)) ||
                slots.Any(s=>s.Grace!=0) || plan.Groups.Any(g=>g.Mode is "restrict" or "replace"))
                reasons.Add("schedule_not_representable");
            if(!fixture.Validity || !fixture.Expiry) reasons.Add("expiry_unavailable");
            if(visits && !fixture.VisitLimits) reasons.Add("visit_limits_unavailable");
        }
        return new(plan.Version,until,reasons.ToArray());
    }
}
