using Gymvoryn.Devices.Core;

namespace Gymvoryn.Infrastructure.Identity;

public sealed record ReportSlotAssignment(Guid Member, TimeSlot Slot, DateOnly GroupFrom,
    DateOnly GroupUntil, DateOnly[] GroupHolidays);
public sealed record ReportSlotPackageAssignment(string Package, int PackageVersion, TimeSlot Slot,
    DateOnly GroupFrom, DateOnly GroupUntil, DateOnly[] GroupHolidays);
public sealed record ReportSlotSnapshot(Guid Controller, long Revision, DateTimeOffset Recorded,
    ReportSlotAssignment[] Assignments, bool HasPackageSlotRules,
    ReportSlotPackageAssignment[]? PackageAssignments = null);
public sealed record ReportSlotVisit(Guid Operation, Guid Member, DateTimeOffset At,
    DateTime LocalAt, bool EligibleEntryObservation, string? Package = null, int? PackageVersion = null);
public sealed record ReportSlotCurrentMembership(Guid Member, string Package, int PackageVersion);
public sealed record ReportSlotUsage(Guid Slot, string Name, bool FullDay,
    int AssignedMembers, int EntryObservations, int UniqueMembers);
public sealed record ReportSlotAnalytics(bool Available, string? UnavailableReason,
    int AttributedObservations, ReportSlotUsage[] Slots);

/// <summary>Attributes each eligible observation to one desired logical slot, never to physical entry proof.</summary>
public static class ReportSlotAnalyticsBuilder
{
    public static ReportSlotAnalytics Build(DateTimeOffset through, DateOnly throughDay,
        IEnumerable<ReportSlotVisit> sourceVisits, IEnumerable<ReportSlotSnapshot> sourceSnapshots,
        bool historyComplete = true, IEnumerable<ReportSlotCurrentMembership>? currentMemberships = null)
    {
        if (!historyComplete) return new(false, "policy_history_limit", 0, []);
        var visits=sourceVisits.Where(x=>x.EligibleEntryObservation).ToArray();
        if (visits.Any(x=>x.Operation==Guid.Empty || x.Member==Guid.Empty || x.LocalAt.Kind!=DateTimeKind.Unspecified) ||
            visits.Select(x=>x.Operation).Distinct().Count()!=visits.Length)
            throw new InvalidDataException("Duplicate or invalid slot attribution observation.");
        var snapshots=sourceSnapshots.OrderBy(x=>x.Recorded).ThenBy(x=>x.Revision).ToArray();
        if(snapshots.Any(x=>x.Controller==Guid.Empty || x.Revision<=0 || x.Assignments.Any(a=>a.Member==Guid.Empty || !a.Slot.Valid ||
            a.GroupFrom.Year<2000 || a.GroupUntil<a.GroupFrom || a.GroupHolidays is null) ||
            (x.PackageAssignments??[]).Any(a=>string.IsNullOrWhiteSpace(a.Package) || a.PackageVersion<1 || !a.Slot.Valid ||
                a.GroupFrom.Year<2000 || a.GroupUntil<a.GroupFrom || a.GroupHolidays is null)) ||
            snapshots.Select(x=>x.Revision).Distinct().Count()!=snapshots.Length)
            throw new InvalidDataException("Invalid slot policy snapshot.");
        if(snapshots.Any(x=>x.HasPackageSlotRules)) return new(false,"unsupported_access_policy_semantics",0,[]);

        var latest=snapshots.Where(x=>x.Recorded<=through).GroupBy(x=>x.Controller)
            .Select(g=>g.OrderByDescending(x=>x.Recorded).ThenByDescending(x=>x.Revision).First()).ToArray();
        var current= currentMemberships?.ToArray()??[];
        if(current.Any(x=>x.Member==Guid.Empty || string.IsNullOrWhiteSpace(x.Package) || x.PackageVersion<1))
            throw new InvalidDataException("Invalid current membership package identity.");
        var active=latest.SelectMany(x=>x.Assignments).Where(x=>Open(x.Slot,x.GroupFrom,x.GroupUntil,x.GroupHolidays,throughDay))
            .Select(x=>(x.Slot,x.Member)).Concat(latest.SelectMany(x=>x.PackageAssignments??[])
                .Where(x=>Open(x.Slot,x.GroupFrom,x.GroupUntil,x.GroupHolidays,throughDay))
                .Join(current,p=> (p.Package,p.PackageVersion),m=>(m.Package,m.PackageVersion),(p,m)=>(p.Slot,m.Member)))
            .DistinctBy(x=>(x.Member,x.Slot.Id)).ToArray();
        var counts=active.GroupBy(x=>x.Slot.Id).ToDictionary(g=>g.Key,x=>new
        { Slot=x.First().Slot,Members=x.Select(y=>y.Member).Distinct().Count() });
        var observations=new Dictionary<Guid,List<ReportSlotVisit>>();
        foreach(var visit in visits)
        {
            var policy=snapshots.Where(x=>x.Recorded<=visit.At).GroupBy(x=>x.Controller)
                .Select(g=>g.OrderByDescending(x=>x.Recorded).ThenByDescending(x=>x.Revision).First()).ToArray();
            var day=DateOnly.FromDateTime(visit.LocalAt);
            var direct=policy.SelectMany(x=>x.Assignments).Where(x=>x.Member==visit.Member && Open(x.Slot,x.GroupFrom,x.GroupUntil,x.GroupHolidays,day) && x.Slot.Open(visit.LocalAt))
                .Select(x=>x.Slot).ToArray();
            var package=visit.Package is not null && visit.PackageVersion.HasValue
                ?policy.SelectMany(x=>x.PackageAssignments??[]).Where(x=>x.Package==visit.Package && x.PackageVersion==visit.PackageVersion &&
                    Open(x.Slot,x.GroupFrom,x.GroupUntil,x.GroupHolidays,day) && x.Slot.Open(visit.LocalAt)).Select(x=>x.Slot)
                :[];
            var candidates=direct.Concat(package).DistinctBy(x=>x.Id).ToArray();
            if(candidates.Length==0) continue;
            // The shortest open interval wins; slot id breaks ties to keep counts deterministic.
            var selected=candidates.OrderBy(Duration).ThenBy(x=>x.Id).First().Id;
            if(!observations.TryGetValue(selected,out var rows)) observations[selected]=rows=[];
            rows.Add(visit);
        }
        var slotIds=counts.Keys.Union(observations.Keys).Order().ToArray();
        var usages=slotIds.Select(id=>
        {
            var slot=counts.TryGetValue(id,out var found)?found.Slot:
                snapshots.SelectMany(x=>x.Assignments.Select(a=>a.Slot).Concat((x.PackageAssignments??[]).Select(a=>a.Slot))).First(x=>x.Id==id);
            var rows=observations.GetValueOrDefault(id)??[];
            return new ReportSlotUsage(id,slot.Name,slot.FullDay,found?.Members??0,rows.Count,
                rows.Select(x=>x.Member).Distinct().Count());
        }).ToArray();
        return new(true,null,observations.Values.Sum(x=>x.Count),usages);
    }

    private static int Duration(TimeSlot slot)=>slot.FullDay?1440:
        slot.End>slot.Start?slot.End-slot.Start:1440-slot.Start+slot.End;

    private static bool Open(TimeSlot slot,DateOnly from,DateOnly until,DateOnly[] holidays,DateOnly day)=>
        slot.Active && day>=slot.From && (slot.Until is null || day<=slot.Until) && day>=from && day<=until &&
        !holidays.Contains(day) && !slot.Holidays.Contains(day);
}
