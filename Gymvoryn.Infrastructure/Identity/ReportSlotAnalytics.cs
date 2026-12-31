using Gymvoryn.Devices.Core;

namespace Gymvoryn.Infrastructure.Identity;

public sealed record ReportSlotAssignment(Guid Member, TimeSlot Slot, DateOnly GroupFrom,
    DateOnly GroupUntil, DateOnly[] GroupHolidays);
public sealed record ReportSlotSnapshot(Guid Controller, long Revision, DateTimeOffset Recorded,
    ReportSlotAssignment[] Assignments, bool HasPackageSlotRules);
public sealed record ReportSlotVisit(Guid Operation, Guid Member, DateTimeOffset At,
    DateTime LocalAt, bool EligibleEntryObservation);
public sealed record ReportSlotUsage(Guid Slot, string Name, bool FullDay,
    int AssignedMembers, int EntryObservations, int UniqueMembers);
public sealed record ReportSlotAnalytics(bool Available, string? UnavailableReason,
    int AttributedObservations, ReportSlotUsage[] Slots);

/// <summary>Attributes each eligible observation to one desired logical slot, never to physical entry proof.</summary>
public static class ReportSlotAnalyticsBuilder
{
    public static ReportSlotAnalytics Build(DateTimeOffset through, DateOnly throughDay,
        IEnumerable<ReportSlotVisit> sourceVisits, IEnumerable<ReportSlotSnapshot> sourceSnapshots,
        bool historyComplete = true)
    {
        if (!historyComplete) return new(false, "policy_history_limit", 0, []);
        var visits=sourceVisits.Where(x=>x.EligibleEntryObservation).ToArray();
        if (visits.Any(x=>x.Operation==Guid.Empty || x.Member==Guid.Empty || x.LocalAt.Kind!=DateTimeKind.Unspecified) ||
            visits.Select(x=>x.Operation).Distinct().Count()!=visits.Length)
            throw new InvalidDataException("Duplicate or invalid slot attribution observation.");
        var snapshots=sourceSnapshots.OrderBy(x=>x.Recorded).ThenBy(x=>x.Revision).ToArray();
        if(snapshots.Any(x=>x.Controller==Guid.Empty || x.Revision<=0 || x.Assignments.Any(a=>a.Member==Guid.Empty || !a.Slot.Valid ||
            a.GroupFrom.Year<2000 || a.GroupUntil<a.GroupFrom || a.GroupHolidays is null)) ||
            snapshots.Select(x=>x.Revision).Distinct().Count()!=snapshots.Length)
            throw new InvalidDataException("Invalid slot policy snapshot.");
        if(snapshots.Any(x=>x.HasPackageSlotRules)) return new(false,"package_slot_resolution_unavailable",0,[]);

        var latest=snapshots.Where(x=>x.Recorded<=through).GroupBy(x=>x.Controller)
            .Select(g=>g.OrderByDescending(x=>x.Recorded).ThenByDescending(x=>x.Revision).First()).ToArray();
        var active=latest.SelectMany(x=>x.Assignments).Where(x=>x.Slot.Active && throughDay>=x.Slot.From &&
                (x.Slot.Until is null || throughDay<=x.Slot.Until) && throughDay>=x.GroupFrom &&
                throughDay<=x.GroupUntil && !x.GroupHolidays.Contains(throughDay) && !x.Slot.Holidays.Contains(throughDay))
            .GroupBy(x=>(x.Member,x.Slot.Id))
            .Select(g=>g.OrderByDescending(x=>x.GroupFrom).First()).ToArray();
        var counts=active.GroupBy(x=>x.Slot.Id).ToDictionary(g=>g.Key,g=>new
        {
            Slot=g.First().Slot,Members=g.Select(x=>x.Member).Distinct().Count()
        });
        var observations=new Dictionary<Guid,List<ReportSlotVisit>>();
        foreach(var visit in visits)
        {
            var assignmentRows=snapshots.Where(x=>x.Recorded<=visit.At).GroupBy(x=>x.Controller)
                .Select(g=>g.OrderByDescending(x=>x.Recorded).ThenByDescending(x=>x.Revision).First()).SelectMany(x=>x.Assignments)
                .Where(x=>x.Member==visit.Member && visit.LocalAt.Date>=x.GroupFrom.ToDateTime(TimeOnly.MinValue) &&
                    visit.LocalAt.Date<=x.GroupUntil.ToDateTime(TimeOnly.MinValue) && !x.GroupHolidays.Contains(DateOnly.FromDateTime(visit.LocalAt)) &&
                    x.Slot.Open(visit.LocalAt))
                .GroupBy(x=>x.Slot.Id).Select(g=>g.OrderByDescending(x=>x.GroupFrom).First()).ToArray();
            if(assignmentRows.Length==0) continue;
            // The shortest open interval wins; slot id breaks ties to keep counts deterministic.
            var selected=assignmentRows.OrderBy(x=>Duration(x.Slot)).ThenBy(x=>x.Slot.Id).First().Slot.Id;
            if(!observations.TryGetValue(selected,out var rows)) observations[selected]=rows=[];
            rows.Add(visit);
        }
        var slotIds=counts.Keys.Union(observations.Keys).Order().ToArray();
        var usages=slotIds.Select(id=>
        {
            var slot=counts.TryGetValue(id,out var found)?found.Slot:
                snapshots.SelectMany(x=>x.Assignments).First(x=>x.Slot.Id==id).Slot;
            var rows=observations.GetValueOrDefault(id)??[];
            return new ReportSlotUsage(id,slot.Name,slot.FullDay,found?.Members??0,rows.Count,
                rows.Select(x=>x.Member).Distinct().Count());
        }).ToArray();
        return new(true,null,observations.Values.Sum(x=>x.Count),usages);
    }

    private static int Duration(TimeSlot slot)=>slot.FullDay?1440:
        slot.End>slot.Start?slot.End-slot.Start:1440-slot.Start+slot.End;
}
