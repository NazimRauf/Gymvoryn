namespace Gymvoryn.Billing;

public sealed class BillingRule : Exception;
public sealed record Plan(string Code, int Version, string Name, string Description, string Currency, decimal Monthly,
 decimal Yearly, int TrialDays, int Branches, int Installations, int Devices, int Staff, int Members, string[] Features, bool Active)
{
    public void Validate()
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(Code ?? "", @"\A[A-Z0-9_-]{2,32}\z") ||
        !System.Text.RegularExpressions.Regex.IsMatch(Currency ?? "", @"\A[A-Z]{3}\z") ||
        !Ledger.Text(Name, 100) || !Ledger.Text(Description, 500) || Version < 1 || TrialDays is < 0 or > 365 ||
        new[] { Branches, Installations, Devices, Staff, Members }.Any(x => x < 0) || Features == null || Features.Length > 50 ||
        Features.Any(x => !Ledger.Text(x, 60)) || Features.Distinct().Count() != Features.Length) throw new BillingRule();
        Ledger.Money(Monthly); Ledger.Money(Yearly);
    }
}
public sealed record Terms(string Code, int Version, bool Annual, int Grace, int Lead, bool Auto,
 decimal? Custom = null, decimal Fixed = 0, decimal Percent = 0, DateOnly? Until = null, decimal Tax = 0);
public sealed record Period(Guid Subscription, Plan Plan, Terms Terms, DateOnly Anchor, int Index, DateOnly Start, DateOnly End, bool Trial);
public sealed record Line(decimal Price, decimal Discount, decimal Tax)
{
    public decimal Total => Price - Discount + Tax;
}
public sealed record Invoice(Guid Id, string Customer, DateOnly Issued, DateOnly Due, Period Period, Line Line)
{
    public string Number => "GV-" + Id.ToString("N").ToUpperInvariant();
}
public sealed record Command(string Action, Guid Key, int Expected, Terms? Terms = null, Guid? Invoice = null, Guid? Payment = null,
 decimal Amount = 0, string? Currency = null, string? Reference = null, string? Method = null, DateOnly? Date = null, int Days = 0);
public sealed record Entry(Guid Actor, DateTimeOffset At, Command Request, Period? Period = null, Invoice? Invoice = null);
public sealed record Balance(Invoice Invoice, decimal Paid, decimal Credits, decimal Pending, decimal Due, string Status);
public sealed record Entitlement(Guid Tenant, Guid Subscription, int Revision, Plan Plan, DateOnly From, DateOnly Until)
{
    public bool Allows(string feature, DateOnly today) => From <= today && today < Until && Plan.Features.Contains(feature);
}
public sealed record Statement(Guid Tenant, string Customer, int Version, string Status, Period? Current, Period? Next,
 Entitlement? Entitlement, Balance[] Invoices, Entry[] History);

public sealed class Ledger(Guid tenant, string customer, Entry[] entries)
{
    public static bool Text(string? s, int max) => !string.IsNullOrWhiteSpace(s) && s == s.Trim() && s.Length <= max && !s.Any(char.IsControl);
    public static void Money(decimal n)
    {
        if (n <= 0 || n > 999999999999m || decimal.Round(n, 2) != n) throw new BillingRule();
    }
    public static DateOnly Boundary(DateOnly anchor, bool annual, int index) => annual ? anchor.AddYears(index) : anchor.AddMonths(index);
    public static Line Price(Period a)
    {
        var t = a.Terms;
        var amount = t.Custom ?? (t.Annual ? a.Plan.Yearly : a.Plan.Monthly);
        Money(amount);
        if (t.Fixed < 0 || t.Fixed >= amount || t.Percent is < 0 or >= 100 || t.Tax is < 0 or > 100 || t.Fixed * t.Percent != 0 ||
        t.Grace is < 0 or > 365 || t.Lead is < 0 or > 28 || decimal.Round(t.Fixed, 2) != t.Fixed) throw new BillingRule();
        decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
        var discount = t.Until < a.Start ? 0 : t.Fixed + Round(amount * t.Percent / 100);
        if (discount >= amount) throw new BillingRule();
        return new(amount, discount, Round((amount - discount) * t.Tax / 100));
    }
    private Balance Reconcile(Invoice invoice, DateOnly day)
    {
        var rows = entries.Select(x => x.Request).Where(c => c.Invoice == invoice.Id).ToArray();
        var payments = rows.Where(c => c.Action == "record").ToArray();
        var approved = payments.Where(p => rows.Any(c => c.Action == "verify" && c.Payment == p.Key)).ToArray();
        var pending = payments.Except(approved).Where(p => !rows.Any(c => c.Action == "reject" && c.Payment == p.Key)).Sum(p => p.Amount);
        var paid = approved.Sum(p => p.Amount) - rows.Where(c => c.Action is "refund" or "reverse").Sum(c => c.Amount);
        var credits = rows.Where(c => c.Action == "credit").Sum(c => c.Amount);
        var due = invoice.Line.Total - paid - credits;
        return new(invoice, paid, credits, pending, due, due == 0 ? "Settled" : day > invoice.Due ? "Overdue" : paid > 0 ? "Partial" : "Issued");
    }
    public Statement Read(DateOnly day)
    {
        var bills = entries.Where(e => e.Invoice != null).Select(e => Reconcile(e.Invoice!, day)).ToArray();
        var periods = entries.Select(e => e.Period).OfType<Period>().ToArray();
        var current = periods.LastOrDefault(p => p.Start <= day);
        var next = periods.LastOrDefault(p => p.Start > day);
        var control = entries.LastOrDefault(e => e.Request.Action is "cancel" or "suspend" or "resume")?.Request.Action;
        var status = "Unassigned";
        Entitlement? grant = null;
        if (current != null)
        {
            var bill = bills.LastOrDefault(b => b.Invoice.Period.Start == current.Start);
            var settled = bill != null && bill.Due == 0 && bill.Paid > 0;
            var overdue = current.Trial || settled ? current.End : current.Start;
            status = control == "cancel" ? "Cancelled" : control == "suspend" ? "Suspended" :
            current.Trial && day < current.End ? "Trial" : settled && day < current.End ? "Active" :
            !current.Trial && !settled && day == current.Start ? "Pending" :
            day >= overdue.AddDays(current.Terms.Grace) ? "Expired" : day == overdue ? "PastDue" : "GracePeriod";
            if (status is "Active" or "Trial") grant = new(tenant, current.Subscription, entries.Length, current.Plan, current.Start, current.End);
        }
        return new(tenant, customer, entries.Length, status, current, next, grant, bills, entries);
    }

    public Entry Decide(Command c, Guid actor, DateTimeOffset now, Plan? plan = null)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var s = Read(today);
        if (c.Key == Guid.Empty || c.Expected != entries.Length || actor == Guid.Empty || entries.Any(x => x.Request.Key == c.Key)) throw new BillingRule();
        var financial = c.Action is "record" or "verify" or "reject" or "credit" or "refund" or "reverse";
        if (financial != c.Invoice.HasValue ||
            (c.Action is "refund" or "reverse" or "verify" or "reject") != c.Payment.HasValue ||
            (c.Action is "assign" or "trial" or "change") != (c.Terms != null) ||
            (c.Action != "extend" && c.Days != 0) ||
            (c.Action is not ("record" or "credit" or "refund" or "reverse") &&
             (c.Amount != 0 || c.Reference != null || c.Date != null || c.Method != null)) ||
            (c.Method != null && c.Method.Length > 40)) throw new BillingRule();
        var e = new Entry(actor, now, c);
        var a = s.Current;
        if (c.Action is "assign" or "trial" or "renew" or "change")
        {
            bool initial = c.Action is "assign" or "trial";
            if (initial != (a == null) || s.Next != null || s.Status is "Cancelled" or "Suspended") throw new BillingRule();
            var renewal = c.Action == "renew";
            var terms = renewal ? a!.Terms : c.Terms ?? throw new BillingRule();
            var p = renewal ? a!.Plan : plan ?? throw new BillingRule();
            p.Validate();
            if (!renewal && !p.Active || terms.Code != p.Code || terms.Version != p.Version) throw new BillingRule();
            if (a != null && !a.Trial && s.Invoices.Last().Due != 0) throw new BillingRule();
            var start = a == null || a.End < today ? today : a.End;
            var continuous = renewal && !a!.Trial && start == a.End;
            var anchor = continuous ? a!.Anchor : start;
            var index = continuous ? a!.Index + 1 : 0;
            bool trial = c.Action == "trial";
            if (trial && p.TrialDays == 0) throw new BillingRule();
            var end = trial ? start.AddDays(p.TrialDays) : Boundary(anchor, terms.Annual, index + 1);
            var period = new Period(a?.Subscription ?? c.Key, p, terms, anchor, index, start, end, trial);
            var line = Price(period);
            return e with { Period = period, Invoice = trial ? null : new(c.Key, customer, today, start, period, line) };
        }
        if (a == null) throw new BillingRule();
        if (c.Action == "extend" && s.Status == "Trial" && s.Next == null && c.Days is > 0 and <= 365)
            return e with { Period = a with { End = a.End.AddDays(c.Days) } };
        if (c.Action == "cancel" && s.Status != "Cancelled" && s.Next == null ||
        c.Action == "suspend" && s.Status is ("Active" or "Trial") ||
        c.Action == "resume" && s.Status == "Suspended") return e;
        var bill = s.Invoices.SingleOrDefault(b => b.Invoice.Id == c.Invoice) ?? throw new BillingRule();
        var rows = entries.Select(x => x.Request).Where(x => x.Invoice == c.Invoice).ToArray();
        if (c.Action is "record" or "credit" or "refund" or "reverse")
        {
            Money(c.Amount);
            if (c.Currency != bill.Invoice.Period.Plan.Currency || !Text(c.Reference, 100) ||
            entries.Any(x => x.Request.Reference != null && string.Equals(x.Request.Reference, c.Reference, StringComparison.OrdinalIgnoreCase))) throw new BillingRule();
            if (c.Action is "record" or "credit")
            {
                if (c.Amount > bill.Due - bill.Pending || c.Action == "credit" && c.Amount == bill.Due && bill.Paid == 0) throw new BillingRule();
                if (c.Action == "record" && (!Text(c.Method, 40) || c.Date == null || c.Date > today || c.Date < bill.Invoice.Issued)) throw new BillingRule();
                return e;
            }
        }
        var payment = rows.SingleOrDefault(x => x.Action == "record" && x.Key == c.Payment) ?? throw new BillingRule();
        if (c.Action is "verify" or "reject" && !rows.Any(x => x.Payment == payment.Key && x.Action is "verify" or "reject")) return e;
        if (c.Action is "refund" or "reverse" && rows.Any(x => x.Action == "verify" && x.Payment == payment.Key))
        {
            var remaining = payment.Amount - rows.Where(x => x.Payment == payment.Key && x.Action is "refund" or "reverse").Sum(x => x.Amount);
            if (c.Amount <= remaining && (c.Action != "reverse" || remaining == c.Amount)) return e;
        }
        throw new BillingRule();
    }
}
