using Gymvoryn.Domain.Members;

namespace Gymvoryn.Backup;

public enum JournalKind { Invoice, Payment, Refund, Attendance, Member, Permission, Access, Outbox }
public sealed record JournalIdentity(JournalKind Kind,Guid Operation,Guid Device=default);
public sealed record JournalObservation(Owner Owner,JournalIdentity Identity,string Fingerprint);
public enum ReconcileAction { AlreadyAccepted, PullAuthoritative, HoldUnacknowledged, Conflict }
public sealed record RecoveryDecision(JournalIdentity Identity,ReconcileAction Action);
public sealed record DeviceRecovery(long AttendanceOffset,long AccessOffset,int Desired,bool Revoked)
{
    public bool RequiresReview(DeviceRecovery cloud)=>Revoked || cloud.Revoked ||
        Desired!=cloud.Desired || AttendanceOffset!=cloud.AttendanceOffset || AccessOffset!=cloud.AccessOffset;
}
public static class Reconciliation
{
    // This is a read-only comparison. No path from a restored outbox to a live sender.
    public static RecoveryDecision[] Compare(Owner owner,IEnumerable<JournalObservation> restored,
        IEnumerable<JournalObservation> authoritative)
    {
        Dictionary<JournalIdentity,string> Index(IEnumerable<JournalObservation> rows)
        {
            var map=new Dictionary<JournalIdentity,string>();
            foreach(var row in rows)
            {
                if(!owner.Valid || owner!=row.Owner) throw new UnauthorizedAccessException();
                var id=row.Identity;
                if(!Enum.IsDefined(id.Kind) || id.Operation==Guid.Empty || string.IsNullOrWhiteSpace(row.Fingerprint) ||
                    id.Kind is JournalKind.Access or JournalKind.Permission && id.Device==Guid.Empty ||
                    !map.TryAdd(id,row.Fingerprint) && map[id]!=row.Fingerprint) throw new InvalidDataException();
            }
            return map;
        }
        var local=Index(restored);
        var cloud=Index(authoritative);
        return local.Keys.Union(cloud.Keys).Select(id=>new RecoveryDecision(id,
            !local.ContainsKey(id)?ReconcileAction.PullAuthoritative:
            !cloud.ContainsKey(id)?ReconcileAction.HoldUnacknowledged:
            local[id]==cloud[id]?ReconcileAction.AlreadyAccepted:ReconcileAction.Conflict)).ToArray();
    }

    public static void CheckLedger(Owner owner,FinancialEvent[] events,DateOnly day,
        IReadOnlyDictionary<(string Currency,string Account),decimal> expectedBalances)
    {
        if(!owner.Valid || owner.Boundary==Boundary.Platform) throw new UnauthorizedAccessException();
        var seen=new HashSet<Guid>();
        var book=new BranchBook(events);
        var open=new HashSet<Guid>();
        foreach(var e in events)
        {
            var c=e.Command;
            if(e.Tenant!=owner.Tenant || c.Branch!=owner.Branch) throw new UnauthorizedAccessException();
            if(e.Actor==Guid.Empty || c.Operation==Guid.Empty || !seen.Add(c.Operation) ||
                e.Journal.Any(j=>j.Debit<0 || j.Credit<0 || j.Debit>0 && j.Credit>0) ||
                e.Journal.Sum(x=>x.Debit)!=e.Journal.Sum(x=>x.Credit)) throw new InvalidDataException();
            if(e.Entry?.Action=="open") open.Add(c.Operation);
            if(e.Entry is {Action:"close"} close && (!close.Target.HasValue || !open.Remove(close.Target.Value)))
                throw new InvalidDataException();
            if(e.CashSession is Guid session && !open.Contains(session)) throw new InvalidDataException();
            if(e.Entry==null && c.Action is "refund" or "reverse" && (c.Source==null || !seen.Contains(c.Source.Value) ||
                c.Source==c.Operation)) throw new InvalidDataException();
        }
        foreach(var group in events.Where(x=>x.Entry==null).GroupBy(e=>e.Command.Member))
        {
            var member=new MemberLedger(group);
            if(member.Invoices(day).Any(i=>i.Outstanding<0) || member.Payments().Any(p=>p.Advance<0 ||
                p.Refunded>p.Document.Command.Amount)) throw new InvalidDataException();
        }
        foreach(var account in expectedBalances)
            if(book.Balance(account.Key.Account,account.Key.Currency)!=account.Value) throw new InvalidDataException();
    }
}
