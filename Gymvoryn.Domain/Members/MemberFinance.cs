using Gymvoryn.Domain.Common;
namespace Gymvoryn.Domain.Members;

public sealed record FeeLine(string Name, decimal Amount);
public sealed record FeeAllocation(Guid Invoice, decimal Amount);
public sealed record FeeCommand(Guid Operation, Guid Branch, Guid Member, int Expected, string Action,
 string Currency = "PKR", decimal Amount = 0, Guid? Source = null, string? Method = null, string? Reference = null,
 FeeAllocation[]? Allocations = null, FeeLine[]? Lines = null, decimal Discount = 0, decimal Percent = 0, decimal Tax = 0,
 DateOnly? Due = null, string? Reason = null);
public sealed record JournalEntry(string Account, decimal Debit, decimal Credit);
public sealed record FinancialEvent(Guid Tenant, Guid Actor, DateTimeOffset At, DateOnly Day, int Version,
 FeeCommand Command, string Digest, JournalEntry[] Journal, Guid? Period = null, DateOnly? Start = null, DateOnly? End = null,
 [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] BranchEntry? Entry=null,
 [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] Guid? CashSession=null)
{
    public string Number => (Command.Action == "invoice" ? "INV-" : Command.Action == "payment" ? "RCT-" : "TX-") + Command.Operation.ToString("N").ToUpperInvariant();
}
public sealed record InvoiceBalance(FinancialEvent Document, decimal Paid, decimal Credited, decimal Outstanding, string Status);
public sealed record PaymentBalance(FinancialEvent Document, string Status, decimal Advance, decimal Refunded, FeeAllocation[] Applied, DateOnly? Posted);
public sealed class MemberLedger
{
    private readonly List<FinancialEvent> events;
    public MemberLedger(IEnumerable<FinancialEvent> history) => events = history.ToList();
    private static void Require(bool valid) { if (!valid) throw new BusinessRuleException("finance.invalid"); }
    public static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.ToEven);
    private static bool Money(decimal n) => n >= 0 && n <= 9999999999m && Round(n) == n;
    public static decimal Discount(decimal basis, decimal fixedAmount, decimal percent)
    {
        Require(Money(basis) && Money(fixedAmount) && Money(percent) && percent <= 100 && (fixedAmount == 0 || percent == 0));
        var result = percent == 0 ? fixedAmount : Round(basis * percent / 100);
        Require(result <= basis);
        return result;
    }
    private static JournalEntry[] Pair(string debit, string credit, decimal amount) => amount == 0 ? [] : [new(debit, amount, 0), new(credit, 0, amount)];
    public PaymentBalance[] Payments() => events.Where(e => e.Command.Action == "payment").Select(p =>
    {
        var c = p.Command;
        var linked = events.Where(e => e.Command.Source == c.Operation).ToArray();
        var posted = p.Journal.Length > 0 ? p : linked.SingleOrDefault(e => e.Command.Action is "verify" or "verifyAdvance");
        var applied = new Dictionary<Guid, decimal>();
        decimal refunded = 0;
        foreach (var row in p.Journal.Length > 0 ? linked.Prepend(p) : linked.AsEnumerable())
        {
            var a = row.Command;
            var sign = a.Action is "refund" or "reverse" ? -1 : 1;
            if (sign < 0) refunded += a.Amount;
            foreach (var item in a.Allocations ?? []) applied[item.Invoice] = applied.GetValueOrDefault(item.Invoice) + sign * item.Amount;
        }
        var status = posted == null ? linked.Any(e => e.Command.Action == "reject") ? "Rejected" : "Pending" : linked.Any(e => e.Command.Action == "reverse") ? "Reversed" : refunded == c.Amount ? "Refunded" : "Verified";
        return new PaymentBalance(p, status, posted == null ? 0 : c.Amount - refunded - applied.Values.Sum(), refunded, applied.Where(x => x.Value > 0).Select(x => new FeeAllocation(x.Key, x.Value)).ToArray(), posted?.Day);
    }).ToArray();
    public InvoiceBalance[] Invoices(DateOnly day)
    {
        var payments = Payments();
        return events.Where(e => e.Command.Action == "invoice").Select(e =>
        {
            var c = e.Command;
            var paid = payments.SelectMany(p => p.Applied).Where(a => a.Invoice == c.Operation).Sum(a => a.Amount);
            var credits = events.Where(x => x.Command.Action == "credit" && x.Command.Source == c.Operation).Sum(x => x.Command.Amount);
            var left = c.Amount - paid - credits;
            Require(left >= 0);
            return new InvoiceBalance(e, paid, credits, left, left == 0 ? credits > 0 ? "Credited" : "Paid" : day > c.Due ? "Overdue" : paid > 0 ? "PartiallyPaid" : "Issued");
        }).ToArray();
    }
    public FinancialEvent Post(Guid tenant, Guid actor, DateTimeOffset now, DateOnly day, FeeCommand input, string digest, MembershipPeriod? term = null, bool postCash = false)
    {
        var c = input;
        Require(tenant != Guid.Empty && actor != Guid.Empty && c.Operation != Guid.Empty && c.Member != Guid.Empty && c.Branch != Guid.Empty &&
        c.Currency is { Length: 3 } && c.Currency.All(char.IsAsciiLetterUpper) && Money(c.Amount) && c.Expected == events.Count &&
        events.All(e => e.Tenant == tenant && e.Command.Member == c.Member && e.Command.Branch == c.Branch && e.Command.Operation != c.Operation));
        MemberProfile.Field(c.Reason, 180);
        var invoices = Invoices(day);
        var payments = Payments();
        var allocations = c.Allocations ?? [];
        Require(allocations.Length <= 24 && allocations.All(x => x != null && Money(x.Amount) && x.Amount > 0) && allocations.DistinctBy(x => x.Invoice).Count() == allocations.Length);
        void ValidateTargets(FeeAllocation[] items)
        {
            foreach (var item in items) Require(invoices.Any(i => i.Document.Command.Operation == item.Invoice && i.Document.Command.Currency == c.Currency && i.Outstanding >= item.Amount));
        }
        var sum = allocations.Sum(x => x.Amount);
        var cash = "Collections";
        JournalEntry[] journal;
        if (c.Action != "invoice") Require(c.Lines == null && c.Due == null && c.Discount == 0 && c.Percent == 0 && c.Tax == 0);
        if (c.Action != "payment") Require(c.Reference == null && c.Method == null);
        if (c.Action is "refund" or "reverse" or "credit" or "reject") MemberProfile.Field(c.Reason, 180, true);
        switch (c.Action)
        {
            case "invoice":
                {
                    Require(c.Source == null && allocations.Length == 0 && c.Lines is { Length: > 0 and <= 16 } && Money(c.Tax) && c.Due >= day && c.Due <= day.AddYears(5));
                    foreach (var line in c.Lines!) { if (line == null || !Money(line.Amount)) throw new BusinessRuleException("finance.line"); MemberProfile.Field(line.Name, 120, true); }
                    var gross = c.Lines.Sum(l => l.Amount);
                    var discount = Discount(gross, c.Discount, c.Percent);
                    if (discount != 0 && term == null) MemberProfile.Field(c.Reason, 180, true);
                    var total = gross - discount + c.Tax;
                    Require(Money(total) && c.Amount == 0);
                    c = c with { Amount = total, Discount = discount, Percent = 0 };
                    journal = [.. Pair("Receivable", "Contract charges", gross - discount), .. Pair("Receivable", "Tax payable", c.Tax)];
                    break;
                }
            case "payment":
                {
                    Require(c.Amount > 0 && c.Source == null && sum <= c.Amount && c.Method is "Cash" or "Bank" or "Cheque" or "JazzCash" or "Easypaisa" or "Terminal" or "Other");
                    if (c.Method != "Cash" || c.Reference != null)
                    {
                        if (c.Reference == null) throw new BusinessRuleException("finance.reference");
                        MemberProfile.Field(c.Reference, 48, true);
                        Require(c.Reference!.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_') && c.Reference.Count(char.IsDigit) < 12);
                        c = c with { Reference = c.Reference.ToUpperInvariant() };
                    }
                    ValidateTargets(allocations);
                    journal = postCash && c.Method == "Cash" ? [.. Pair(cash, "Receivable", sum), .. Pair(cash, "Member advances", c.Amount - sum)] : []; break;
                }
            case "credit":
                {
                    Require(c.Amount > 0 && allocations.Length == 0 && invoices.Any(i => i.Document.Command.Operation == c.Source && i.Document.Command.Currency == c.Currency && i.Outstanding >= c.Amount));
                    journal = Pair("Adjustments", "Receivable", c.Amount); break;
                }
            default:
                {
                    var pay = payments.SingleOrDefault(x => x.Document.Command.Operation == c.Source) ?? throw new BusinessRuleException("finance.source");
                    var original = pay.Document.Command;
                    Require(original.Currency == c.Currency);
                    if (c.Action is "verify" or "verifyAdvance" or "reject")
                    {
                        Require(pay.Status == "Pending" && c.Amount == 0 && allocations.Length == 0 && actor != pay.Document.Actor);
                        journal = [];
                        if (c.Action != "reject")
                        {
                            if (c.Action == "verifyAdvance") MemberProfile.Field(c.Reason, 180, true);
                            allocations = c.Action == "verifyAdvance" ? [] : original.Allocations ?? [];
                            ValidateTargets(allocations);
                            sum = allocations.Sum(x => x.Amount);
                            c = c with { Amount = original.Amount, Allocations = allocations };
                            journal = [.. Pair(cash, "Receivable", sum), .. Pair(cash, "Member advances", original.Amount - sum)];
                        }
                    }
                    else if (c.Action == "allocate")
                    {
                        Require(pay.Status == "Verified" && c.Amount == sum && sum > 0 && sum <= pay.Advance);
                        ValidateTargets(allocations);
                        journal = Pair("Member advances", "Receivable", sum);
                    }
                    else
                    {
                        Require(c.Action is "refund" or "reverse" && pay.Status == "Verified" && c.Amount > 0 && sum <= c.Amount && c.Amount - sum <= pay.Advance && actor != pay.Document.Actor);
                        foreach (var a in allocations) Require(pay.Applied.Any(x => x.Invoice == a.Invoice && x.Amount >= a.Amount));
                        if (c.Action == "reverse") Require(pay.Refunded == 0 && c.Amount == original.Amount);
                        journal = [.. Pair("Receivable", cash, sum), .. Pair("Member advances", cash, c.Amount - sum)];
                    }
                    break;
                }
        }
        Require(journal.Sum(j => j.Debit) == journal.Sum(j => j.Credit));
        return new(tenant, actor, now, day, events.Count + 1, c, digest, journal, term?.Id, term?.Start, term?.End);
    }
}
