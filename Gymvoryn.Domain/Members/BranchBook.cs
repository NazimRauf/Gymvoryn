using Gymvoryn.Domain.Common;
namespace Gymvoryn.Domain.Members;

public sealed record BranchCommand(Guid Operation, Guid Branch, int Expected, string Action, string Currency = "PKR",
 string? Code = null, string? Name = null, string? Kind = null, string? Account = null, string? Destination = null,
 string? Category = null, decimal Amount = 0, string? Description = null, string? Payee = null, string? Reference = null,
 Guid? Target = null, Guid? Cashier = null, DateOnly? Date = null);
public sealed record BranchEntry(string Action, string? Code, string? Name, string? Kind, string? Account, string? Destination,
 string? Category, decimal Amount, string? Description, string? Payee, Guid? Target, Guid? Cashier, DateOnly? Date,
 decimal? ExpectedCash = null, decimal? Difference = null, Guid? Session = null);
public sealed class BranchBook(FinancialEvent[] rows)
{
    public FinancialEvent[] Actions => rows.Where(x => x.Entry != null).ToArray();
    private static void Check(bool ok) { if (!ok) throw new BusinessRuleException("branch.invalid"); }
    private static void Required(string? s) => MemberProfile.Field(s, 140, true);
    private static bool Code(string? s) => s is { Length: > 0 and <= 24 } && s.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '-');
    public decimal Balance(string code, string currency) => rows.Where(e => e.Command.Currency == currency).SelectMany(e => e.Journal).Where(j => j.Account == "GL/" + code).Sum(j => j.Debit - j.Credit);
    public bool Active(string code) => !Actions.Any(x => x.Entry!.Action == "disable" && x.Entry.Code == code);
    public FinancialEvent? Last(Guid id) => Actions.LastOrDefault(e => e.Entry!.Target == id);
    public FinancialEvent? Session(string account) => Actions.LastOrDefault(e => e.Entry!.Action == "open" && e.Entry.Account == account && !Actions.Any(c => c.Entry!.Action == "close" && c.Entry.Target == e.Command.Operation));
    public bool Locked(DateOnly day) => new[] { "day", "month" }.Any(kind => Actions.LastOrDefault(e => e.Entry!.Action is "lock" or "unlock" && e.Entry.Kind == kind && e.Entry.Date == (kind == "day" ? day : new DateOnly(day.Year, day.Month, 1)))?.Entry?.Action == "lock");
    public void EnsureOpen(DateOnly day) => Check(!Locked(day));
    public bool Unresolved(FinancialEvent e) => e.Entry is { Action: "close", Difference: not 0m } && !Actions.Any(x => x.Entry!.Action == "resolve" && x.Entry.Target == e.Command.Operation);
    public FinancialEvent LinkMember(FinancialEvent e)
    {
        EnsureOpen(e.Day);
        var money = e.Journal.SingleOrDefault(x => x.Account == "Collections");
        if (money == null) return e;
        var c = e.Command;
        var payment = c.Action == "payment" ? e : rows.Single(x => x.Command.Operation == c.Source);
        if (payment.Command.Method != "Cash") return e;
        var registers = Actions.Where(x => x.Entry!.Action == "register" && x.Command.Currency == c.Currency).ToArray();
        if (registers.Length == 0) return e;
        var cashier = money.Debit > 0 ? payment.Actor : e.Actor;
        var sessions = registers.Select(x => Session(x.Entry!.Account!)).Where(x => x != null && x.Actor == cashier && x.Day == e.Day).ToArray();
        Check(sessions.Length == 1);
        var session = sessions[0]!;
        var code = session.Entry!.Account!;
        Check(Balance(code, c.Currency) >= money.Credit);
        return e with { CashSession = session.Command.Operation, Journal = e.Journal.Select(x => x == money ? x with { Account = "GL/" + code } : x).ToArray() };
    }
    public FinancialEvent Decide(Guid tenant, Guid actor, DateTimeOffset now, DateOnly day, BranchCommand c, string digest)
    {
        Check(c.Operation != Guid.Empty && actor != Guid.Empty && tenant != Guid.Empty && c.Branch != Guid.Empty && rows.All(e => e.Tenant == tenant && e.Command.Branch == c.Branch && e.Command.Operation != c.Operation) &&
        c.Expected == Actions.Length && c.Currency is { Length: 3 } && c.Currency.All(char.IsAsciiLetterUpper) && c.Amount is >= 0 and <= 9999999999m && MemberLedger.Round(c.Amount) == c.Amount);
        foreach (var field in new[] { c.Name, c.Description, c.Payee, c.Kind, c.Code, c.Account, c.Destination, c.Category, c.Reference }) MemberProfile.Field(field, 140);
        if (c.Reference != null) Check(c.Reference.Length <= 48 && c.Reference.All(x => char.IsAsciiLetterOrDigit(x) || x == '-') && c.Reference.Count(char.IsDigit) < 12);
        var action = c.Action;
        var log = Actions;
        var target = log.SingleOrDefault(x => x.Command.Operation == c.Target);
        var t = target?.Entry;
        var a = new BranchEntry(action, c.Code, c.Name, c.Kind, c.Account, c.Destination, c.Category, c.Amount, c.Description, c.Payee, c.Target, c.Cashier, c.Date);
        JournalEntry[] journal = [];
        void Pair(string debit, string credit, decimal amount)
        {
            Check(amount > 0 && debit != credit);
            journal = [new(debit, amount, 0), new(credit, 0, amount)];
        }
        FinancialEvent Lookup(string? code, string type)
        {
            var found = log.SingleOrDefault(x => x.Entry!.Code == code && x.Entry.Action == type && x.Command.Currency == c.Currency);
            if (found == null || !Active(code!)) throw new BusinessRuleException("account.unavailable");
            return found;
        }
        string Asset(string? code, bool spend = false)
        {
            var account = Lookup(code, "account");
            Check(account.Entry!.Kind is "Cash" or "Bank" or "Wallet");
            if (spend) Check(Balance(code!, c.Currency) >= a.Amount);
            if (log.Any(r => r.Entry!.Action == "register" && r.Entry.Account == code))
            {
                var session = Session(code!);
                Check(session != null && session.Actor == actor && session.Day == day);
                a = a with { Session = session!.Command.Operation };
            }
            return "GL/" + code;
        }
        if (action is not ("lock" or "unlock" or "close")) EnsureOpen(day);
        if (c.Target != null) Check(action is ("close" or "resolve" or "dispute" or "generate" or "submit" or "approve" or "reject" or "post" or "reverse") && target != null && target.Command.Currency == c.Currency);
        if (action is "account" or "register" or "category" or "schedule")
        {
            Check(Code(c.Code) && !log.Any(x => x.Entry!.Code == c.Code && x.Entry.Action is "account" or "category" or "register" or "schedule"));
            Required(c.Name);
        }
        switch (action)
        {
            case "account":
                Check(c.Kind is "Cash" or "Bank" or "Wallet" or "Receivable" or "Advance" or "Income" or "Expense");
                break;
            case "category": Check(c.Kind is "Income" or "Expense"); break;
            case "disable":
                Check(Code(c.Code) && Active(c.Code!) && log.Any(x => x.Entry!.Code == c.Code && x.Command.Currency == c.Currency && x.Entry.Action is "account" or "category" or "register" or "schedule"));
                Check(!log.Any(r => r.Entry!.Action == "register" && (r.Entry.Code == c.Code || r.Entry.Account == c.Code) && (Session(r.Entry.Account!) != null || Balance(r.Entry.Account!, r.Command.Currency) != 0)));
                Required(c.Description); break;
            case "policy": Required(c.Description); break;
            case "opening":
                {
                    Check(!log.Any(r => r.Entry!.Action == "register" && r.Entry.Account == c.Account));
                    var account = Lookup(c.Account, "account");
                    Check(!log.Any(x => x.Entry!.Action == "opening" && x.Entry.Account == c.Account) && !rows.SelectMany(x => x.Journal).Any(j => j.Account == "GL/" + c.Account));
                    Required(c.Description);
                    if (account.Entry!.Kind is "Advance" or "Income") Pair("Opening equity", "GL/" + c.Account, c.Amount);
                    else Pair("GL/" + c.Account, "Opening equity", c.Amount);
                    break;
                }
            case "register":
                Check(Lookup(c.Account, "account").Entry!.Kind == "Cash" && c.Cashier is { } cashier && cashier != Guid.Empty && !log.Any(x => x.Entry!.Action == "register" && x.Entry.Account == c.Account));
                break;
            case "open":
                {
                    var register = Lookup(c.Code, "register");
                    var account = register.Entry!.Account!;
                    Lookup(account, "account");
                    Check(register.Entry.Cashier == actor && Session(account) == null && !log.Any(x => x.Entry!.Action == "open" && x.Actor == actor && x.Command.Currency == c.Currency && Session(x.Entry.Account!) == x));
                    var previous = log.LastOrDefault(x => x.Entry!.Action == "close" && x.Entry.Account == account);
                    Check(previous == null || !Unresolved(previous));
                    var expected = Balance(account, c.Currency);
                    if (expected != c.Amount) Required(c.Description);
                    a = a with { Account = account, ExpectedCash = expected, Difference = c.Amount - expected, Target = previous?.Command.Operation, Cashier = actor };
                    break;
                }
            case "close":
                {
                    Check(t?.Action == "open" && target!.Actor == actor && Session(t.Account!) == target);
                    var expected = Balance(t!.Account!, c.Currency);
                    if (expected != c.Amount) Required(c.Description);
                    a = a with { Account = t.Account, Code = t.Code, Cashier = actor, ExpectedCash = expected, Difference = c.Amount - expected, Session = c.Target };
                    break;
                }
            case "resolve":
            case "dispute":
                {
                    Check(t?.Action == "close" && target!.Actor != actor && Unresolved(target));
                    Required(c.Description);
                    var difference = t!.Difference!.Value;
                    a = a with { Account = t.Account, Amount = Math.Abs(difference), Difference = difference };
                    if (action == "resolve")
                    {
                        if (difference > 0) Pair("GL/" + t.Account, "Cash variance", difference);
                        else Pair("Cash variance", "GL/" + t.Account, -difference);
                    }
                    break;
                }
            case "lock":
            case "unlock":
                {
                    Required(c.Description);
                    Check(c.Kind is "day" or "month" && c.Date != null && c.Date <= day);
                    var date = c.Date!.Value;
                    if (c.Kind == "month") date = new(date.Year, date.Month, 1);
                    var last = log.LastOrDefault(x => x.Entry!.Action is "lock" or "unlock" && x.Entry.Kind == c.Kind && x.Entry.Date == date);
                    Check((last?.Entry?.Action == "lock") == (action == "unlock"));
                    if (action == "lock") Check(!log.Any(x => x.Entry!.Action == "open" && Session(x.Entry.Account!) == x && x.Day <= (c.Kind == "day" ? date : date.AddMonths(1).AddDays(-1))));
                    a = a with { Date = date }; break;
                }
            case "transfer":
                Required(c.Reference);
                var source = Asset(c.Account, true);
                var destination = Asset(c.Destination);
                Pair(destination, source, c.Amount);
                break;
            case "draft":
            case "direct":
            case "schedule":
            case "income":
                {
                    Check(c.Amount > 0);
                    Required(c.Description);
                    Required(c.Payee);
                    Lookup(c.Account, "account");
                    Check(Lookup(c.Category, "category").Entry!.Kind == (action == "income" ? "Income" : "Expense"));
                    if (action == "schedule") Check(c.Date != null);
                    if (action == "direct")
                    {
                        var policy = log.LastOrDefault(x => x.Entry!.Action == "policy" && x.Command.Currency == c.Currency);
                        Check(policy != null && c.Amount <= policy.Entry!.Amount);
                        Pair("Expense/" + c.Category, Asset(c.Account, true), c.Amount);
                    }
                    if (action == "income") Pair(Asset(c.Account), "Income/" + c.Category, c.Amount);
                    break;
                }
            case "generate":
                Check(t?.Action == "schedule" && Active(t.Code!) && c.Date is { } due && due <= day && due >= t.Date &&
                due == t.Date!.Value.AddMonths((due.Year - t.Date.Value.Year) * 12 + due.Month - t.Date.Value.Month) &&
                !log.Any(e => e.Entry!.Action == "generate" && e.Entry.Target == c.Target && e.Entry.Date == due));
                a = t! with { Action = action, Date = c.Date, Target = c.Target }; break;
            case "submit":
            case "approve":
            case "reject":
            case "post":
                {
                    Check(t?.Action is "draft" or "generate");
                    var state = Last(c.Target!.Value)?.Entry?.Action;
                    a = t! with { Action = action, Target = c.Target };
                    if (action == "submit") Check(state == null);
                    if (action is "approve" or "reject")
                    {
                        Check(state == "submit" && target!.Actor != actor && Last(c.Target.Value)!.Actor != actor);
                        if (action == "reject") { Required(c.Description); a = a with { Description = c.Description }; }
                    }
                    if (action == "post")
                    {
                        Check(state == "approve");
                        Lookup(a.Category, "category");
                        Pair("Expense/" + a.Category, Asset(a.Account, true), a.Amount);
                    }
                    break;
                }
            case "reverse":
                {
                    Check(t?.Action is "direct" or "post" or "income" or "transfer" && Last(c.Target!.Value) == null);
                    Required(c.Description);
                    a = t! with { Action = action, Target = c.Target, Description = c.Description, Session = null };
                    foreach (var j in target!.Journal) if (j.Account.StartsWith("GL/", StringComparison.Ordinal)) Asset(j.Account[3..], j.Debit > 0);
                    journal = target.Journal.Select(j => new JournalEntry(j.Account, j.Credit, j.Debit)).ToArray();
                    break;
                }
            default: throw new BusinessRuleException("finance.action");
        }
        var command = new FeeCommand(c.Operation, c.Branch, Guid.Empty, c.Expected, "branch", c.Currency, journal.Sum(j => j.Debit), Reference: c.Reference?.ToUpperInvariant());
        return new(tenant, actor, now, day, log.Length + 1, command, digest, journal, Entry: a, CashSession: a.Session);
    }
}
