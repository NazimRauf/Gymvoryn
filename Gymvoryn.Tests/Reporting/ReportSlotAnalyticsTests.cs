using Gymvoryn.Devices.Core;
using Gymvoryn.Infrastructure.Identity;

namespace Gymvoryn.Tests.Reporting;

public sealed class ReportSlotAnalyticsTests
{
    private static readonly DateOnly Monday=new(2026,1,5);
    private static TimeSlot Slot(string name,int start,int end,int[]? days=null)=>new(
        Guid.NewGuid(),name,"Report fixture",start,end,days??[1,2],new(2026,1,1),null,true,false,[]);
    private static ReportSlotAssignment Assignment(Guid member,TimeSlot slot)=>new(member,slot,
        new(2026,1,1),new(2026,12,31),[]);

    [Fact]
    public void AttributesOverlappingAndMultipleSlotsOncePerObservation()
    {
        var controller=Guid.NewGuid(); var member=Guid.NewGuid();
        var slots=new[]{Slot("Early",300,480),Slot("Overlap",360,540),Slot("Afternoon",900,1020),
            Slot("Evening",1020,1260),Slot("Night",1260,120),Slot("Full day",0,1440) with {FullDay=true}};
        var policy=new ReportSlotSnapshot(controller,1,new(2026,1,1,0,0,0,TimeSpan.Zero),
            slots.Select(x=>Assignment(member,x)).ToArray(),false);
        var visits=new[]{
            new ReportSlotVisit(Guid.NewGuid(),member,new(2026,1,5,6,30,0,TimeSpan.Zero),Monday.ToDateTime(new(6,30)),true),
            new ReportSlotVisit(Guid.NewGuid(),member,new(2026,1,6,1,0,0,TimeSpan.Zero),new DateTime(2026,1,6,1,0,0),true),
            new ReportSlotVisit(Guid.NewGuid(),member,new(2026,1,5,12,0,0,TimeSpan.Zero),Monday.ToDateTime(new(12,0)),true)
        };

        var report=ReportSlotAnalyticsBuilder.Build(new(2026,1,6,23,59,0,TimeSpan.Zero),new(2026,1,6),visits,[policy]);

        Assert.True(report.Available);
        Assert.Equal(3,report.AttributedObservations);
        Assert.Equal(6,report.Slots.Length);
        Assert.Equal(3,report.Slots.Sum(x=>x.EntryObservations));
        Assert.All(report.Slots,x=>Assert.InRange(x.EntryObservations,0,1));
        Assert.Equal(1,Assert.Single(report.Slots,x=>x.Name=="Night").EntryObservations);
    }

    [Fact]
    public void ResolvesPolicyRevisionAtObservationTimeAndCurrentAssignmentsAtReportEnd()
    {
        var controller=Guid.NewGuid(); var member=Guid.NewGuid(); var slot=Slot("Morning",300,480);
        var initial=new ReportSlotSnapshot(controller,1,new(2026,1,1,0,0,0,TimeSpan.Zero),[Assignment(member,slot)],false);
        var revoked=new ReportSlotSnapshot(controller,2,new(2026,1,6,0,0,0,TimeSpan.Zero),[],false);
        var visit=new ReportSlotVisit(Guid.NewGuid(),member,new(2026,1,5,6,0,0,TimeSpan.Zero),Monday.ToDateTime(new(6,0)),true);

        var report=ReportSlotAnalyticsBuilder.Build(new(2026,1,7,0,0,0,TimeSpan.Zero),new(2026,1,7),[visit],[initial,revoked]);

        var row=Assert.Single(report.Slots);
        Assert.Equal(1,row.EntryObservations);
        Assert.Equal(0,row.AssignedMembers);
    }

    [Fact]
    public void ReportsUnavailableWhenPackageRulesOrHistoryBoundsPreventCompleteAttribution()
    {
        var controller=Guid.NewGuid(); var slot=Slot("Morning",300,480);
        var snapshot=new ReportSlotSnapshot(controller,1,new(2026,1,1,0,0,0,TimeSpan.Zero),[],true);
        var visits=Array.Empty<ReportSlotVisit>(); var through=new DateTimeOffset(2026,1,7,0,0,0,TimeSpan.Zero);

        Assert.Equal("unsupported_access_policy_semantics",ReportSlotAnalyticsBuilder.Build(through,new(2026,1,7),visits,[snapshot]).UnavailableReason);
        Assert.Equal("policy_history_limit",ReportSlotAnalyticsBuilder.Build(through,new(2026,1,7),visits,[],false).UnavailableReason);
        Assert.True(slot.Valid);
    }

    [Fact]
    public void AttributesPackageSlotOnlyForMatchingMembershipVersion()
    {
        var controller=Guid.NewGuid(); var member=Guid.NewGuid(); var slot=Slot("Package morning",300,480);
        var package=new ReportSlotPackageAssignment("STANDARD",2,slot,new(2026,1,1),new(2026,12,31),[]);
        var policy=new ReportSlotSnapshot(controller,1,new(2026,1,1,0,0,0,TimeSpan.Zero),[],false,[package]);
        var visits=new[]{
            new ReportSlotVisit(Guid.NewGuid(),member,new(2026,1,5,6,0,0,TimeSpan.Zero),Monday.ToDateTime(new(6,0)),true,"STANDARD",2),
            new ReportSlotVisit(Guid.NewGuid(),member,new(2026,1,5,6,30,0,TimeSpan.Zero),Monday.ToDateTime(new(6,30)),true,"STANDARD",1),
            new ReportSlotVisit(Guid.NewGuid(),member,new(2026,1,5,6,45,0,TimeSpan.Zero),Monday.ToDateTime(new(6,45)),true,"OTHER",2)
        };

        var report=ReportSlotAnalyticsBuilder.Build(new(2026,1,7,0,0,0,TimeSpan.Zero),new(2026,1,7),visits,[policy],true,
            [new(member,"STANDARD",2)]);

        var row=Assert.Single(report.Slots);
        Assert.True(report.Available);
        Assert.Equal(1,row.AssignedMembers);
        Assert.Equal(1,row.EntryObservations);
        Assert.Equal(1,row.UniqueMembers);
    }
}
