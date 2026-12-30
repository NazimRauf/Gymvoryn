using Gymvoryn.Backup;
using Gymvoryn.Domain.Members;

namespace Gymvoryn.Tests.Backup;

public class ReconciliationTests
{
    private readonly Owner owner=new(Boundary.Installation,Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
    [Theory]
    [InlineData(JournalKind.Payment)]
    [InlineData(JournalKind.Invoice)]
    [InlineData(JournalKind.Attendance)]
    [InlineData(JournalKind.Refund)]
    public void NeverReplayAcknowledgedOrUncertainOperations(JournalKind kind)
    {
        var row=new JournalObservation(owner,new(kind,Guid.NewGuid()),"fixture");
        var newer=row with {Identity=new(kind,Guid.NewGuid())};
        Assert.Equal(ReconcileAction.AlreadyAccepted,Assert.Single(Reconciliation.Compare(owner,[row,row],[row])).Action);
        Assert.Equal(ReconcileAction.Conflict,Assert.Single(Reconciliation.Compare(owner,[row],[row with {Fingerprint="other"}])).Action);
        var decisions=Reconciliation.Compare(owner,[row],[newer]);
        Assert.Contains(decisions,x=>x.Action==ReconcileAction.PullAuthoritative);
        Assert.Contains(decisions,x=>x.Action==ReconcileAction.HoldUnacknowledged);
        Assert.Throws<UnauthorizedAccessException>(()=>Reconciliation.Compare(owner,[row with {Owner=owner with {Branch=Guid.NewGuid()}}],[]));
    }
    [Fact]
    public void LedgerAndPermissionConflictsStayVisible()
    {
        var stale=new DeviceRecovery(2,4,1,false);
        Assert.True(stale.RequiresReview(stale with {Revoked=true}));
        Assert.True(stale.RequiresReview(stale with {Desired=2}));
        Assert.True(stale.RequiresReview(stale with {AccessOffset=6}));
        var day=new DateOnly(2026,1,1);
        var invoice=new FinancialEvent(owner.Tenant,Guid.NewGuid(),DateTimeOffset.UtcNow,day,1,
            new(Guid.NewGuid(),owner.Branch,Guid.NewGuid(),0,"invoice",Amount:100),"synthetic",
            [new("GL/DESK",100,0),new("Sales",0,100)]);
        var balances=new Dictionary<(string,string),decimal>{{("PKR","DESK"),100}};
        Reconciliation.CheckLedger(owner,[invoice],day,balances);
        Assert.Throws<InvalidDataException>(()=>Reconciliation.CheckLedger(owner,[invoice,invoice],day,balances));
        Assert.Throws<InvalidDataException>(()=>Reconciliation.CheckLedger(owner,[invoice with {Journal=[new("GL/DESK",100,0)]}],day,balances));
        balances[("PKR","DESK")]=1;
        Assert.Throws<InvalidDataException>(()=>Reconciliation.CheckLedger(owner,[invoice],day,balances));
    }
}
