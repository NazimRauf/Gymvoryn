using Gymvoryn.Domain.Members;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Gymvoryn.Infrastructure.Persistence;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed class PeriodClosed : Exception;
internal static partial class MemberApi
{
    private static string Permission(string action) => action switch
    {
        "account" or "category" or "disable" or "register" or "opening" or "policy" or "schedule" => "finance.configure",
        "draft" or "submit" or "generate" => "expenses.create",
        "approve" or "reject" => "expenses.approve",
        "post" or "direct" => "expenses.post",
        "reverse" => "expenses.reverse",
        "income" => "finance.income",
        "transfer" => "finance.transfer",
        "open" => "finance.open",
        "close" => "finance.close",
        "resolve" or "dispute" => "finance.variance",
        "lock" => "finance.period",
        "unlock" => "finance.reopen",
        "recover" => "finance.reconcile",
        _ => throw new InvalidInput()
    };
    private static void MapBook(WebApplication app)
    {
        var root = app.MapGroup("/api/v1/gym/finance/operations").WithMetadata(new Realm(false));
        root.MapPost("", (BranchCommand c, IdentityStore store, RequestIdentity identity, TimeProvider clock, CancellationToken ct) =>
        Run(store, identity, clock, true, async (w, p, branches) =>
        {
            if (!branches.Contains(c.Branch) || !p.Permissions.Contains(Permission(c.Action))) throw new AccessDenied();
            await LockFees(w);
            var rows = await History(w, c.Branch);
            var book = new BranchBook(rows);
            var prior = rows.SingleOrDefault(x => x.Command.Operation == c.Operation);
            if (prior != null) return prior.Actor == p.UserId && prior.Digest == Hash(c) ? prior : throw new DbUpdateConcurrencyException();
            if (book.Actions.Length != c.Expected) throw new DbUpdateConcurrencyException();
            var now = clock.GetUtcNow();
            var today = DateOnly.FromDateTime(await LocalTime(w, now));
            if (c.Action == "recover")
            {
                if (!p.Permissions.Contains("finance.approve") || c.Target != c.Operation || rows.Any(x => x.Period == c.Target)) throw new AccessDenied();
                var past = (await Events(w, c.Branch).ToArrayAsync(ct)).Select(x => x.Decode()).ToArray();
                if (past.LastOrDefault(x => x.Term?.Id == c.Target)?.Term?.Cancelled != false) throw new InvalidInput();
                var source = past.SingleOrDefault(x => x.Operation == c.Target && x.Action is "assign" or "renew") ?? throw new InvalidInput();
                if (source.Term!.Plan.Currency != c.Currency || source.Term.Plan.Price + source.Term.Joining - source.Term.Discount != c.Amount) throw new DbUpdateConcurrencyException();
                await BillTerm(w, source with { Actor = p.UserId, At = now }, today, Hash(c));
                w.Record("finance.recover", c.Operation);
                return (await History(w, c.Branch)).Single(e => e.Period == c.Operation);
            }
            if (c.Action == "register" && c.Cashier != p.UserId)
            {
                if (!await w.Accounts.AnyAsync(x => x.Id == c.Cashier && x.Active && x.Role == "Receptionist", ct) ||
         !await w.Db.Set<BranchGrant>().AnyAsync(x => x.ScopeId == w.Scope && x.UserId == c.Cashier && x.BranchId == c.Branch && x.Enabled, ct)) throw new AccessDenied();
            }
            if (c.Action == "reverse" && !p.Permissions.Contains("finance.approve")) throw new AccessDenied();
            var e = book.Decide(w.Scope, p.UserId, now, today, c, Hash(c));
            await InsertFee(w, e);
            w.Record("book." + c.Action, c.Operation);
            return e;
        }, ct, "finance"));
        root.MapGet("", (Guid branch, string currency, int? page, string? search, string? category, string? section, DateOnly? from, DateOnly? to, bool? export, IdentityStore store, RequestIdentity identity, TimeProvider clock, CancellationToken ct) =>
        Run<IResult>(store, identity, clock, false, async (w, p, branches) =>
        {
            bool can(string k) => p.Permissions.Contains(k);
            var reports = can("finance.reports");
            if (!branches.Contains(branch) || !(reports || can("expenses.view") || can("finance.accounts") || can("finance.open")) ||
     export == true && (!reports || !can("finance.export"))) throw new AccessDenied();
            var index = page ?? 1;
            if (currency.Length != 3 || index is < 1 or > 100000 || search?.Length > 100 || from > to) throw new InvalidInput();
            var today = DateOnly.FromDateTime(await LocalTime(w, clock.GetUtcNow()));
            var all = await History(w, branch);
            var book = new BranchBook(all);
            var rows = all.Where(x => x.Command.Currency == currency).ToArray();
            var actions = book.Actions.Where(x => x.Command.Currency == currency).ToArray();
            var window = rows.Where(x => (from == null || x.Day >= from) && (to == null || x.Day <= to)).ToArray();
            var details = reports || can("finance.accounts");
            bool InSection(FinancialEvent e) => section switch
            {
                "Expenses" => e.Entry?.Action is "draft" or "schedule" or "generate" or "submit" or "reject" or "approve" or "post" or "direct" || e.Entry?.Action == "reverse" && e.Journal.Any(j => j.Account.StartsWith("Expense/", StringComparison.Ordinal)),
                "Transfers" => e.Entry?.Action == "transfer" || e.Entry?.Action == "reverse" && e.Entry.Destination != null,
                "Other income" => e.Entry?.Action == "income" || e.Entry?.Action == "reverse" && e.Journal.Any(j => j.Account.StartsWith("Income/", StringComparison.Ordinal)),
                "Reconciliation" => e.Entry?.Action is "resolve" or "dispute" or "close",
                "Periods" => e.Entry?.Action is "lock" or "unlock",
                _ => true
            };
            var filtered = window.Where(InSection).Where(x => details || can("expenses.view") && x.Entry?.Action is "draft" or "submit" or "approve" or "reject" or "post" or "direct" or "generate" ||
     x.Actor == p.UserId && x.Entry?.Action is "open" or "close")
     .Where(x => (string.IsNullOrEmpty(category) || x.Entry?.Category == category) && (string.IsNullOrWhiteSpace(search) ||
     string.Join(" ", x.Entry?.Description, x.Entry?.Payee, x.Command.Reference, x.Number, x.Entry?.Account).Contains(search, StringComparison.OrdinalIgnoreCase))).Reverse().ToArray();
            if (export == true)
            {
                static string Safe(string? s) => "\"'" + (s ?? "").Replace("\"", "\"\"") + "\"";
                var csv = "Date,Operation,Action,Account,Debit,Credit,Currency\r\n" + string.Join("\r\n", filtered.SelectMany(x => x.Journal.Select(j => FormattableString.Invariant($"{x.Day:yyyy-MM-dd},{x.Command.Operation},{Safe(x.Entry?.Action ?? x.Command.Action)},{Safe(j.Account)},{j.Debit},{j.Credit},{Safe(currency)}"))));
                w.Record("book.export");
                return Results.File(System.Text.Encoding.UTF8.GetBytes(csv), "text/csv", "statement.csv");
            }
            var accounts = actions.Where(x => x.Entry!.Action == "account").Select(x => new { x.Entry!.Code, x.Entry.Name, x.Entry.Kind, active = book.Active(x.Entry.Code!), balance = book.Balance(x.Entry.Code!, currency) });
            var registers = actions.Where(x => x.Entry!.Action == "register" && (details || x.Entry.Cashier == p.UserId)).Select(x => new { x.Entry!.Code, x.Entry.Name, x.Entry.Account, x.Entry.Cashier, active = book.Active(x.Entry.Code!), session = book.Session(x.Entry.Account!)?.Command.Operation, expected = book.Balance(x.Entry.Account!, currency) });
            var trial = window.SelectMany(x => x.Journal).GroupBy(j => j.Account).Select(g => new { account = g.Key, debit = g.Sum(x => x.Debit), credit = g.Sum(x => x.Credit) });
            var cash = accounts.Where(x => x.Kind == "Cash").Select(x => "GL/" + x.Code).ToHashSet();
            decimal Net(FinancialEvent e, string prefix) => e.Journal.Where(j => j.Account.StartsWith(prefix, StringComparison.Ordinal)).Sum(j => j.Debit - j.Credit);
            decimal Collected(FinancialEvent e) => e.Command.Action is "payment" or "verify" or "verifyAdvance" ? e.Journal.Sum(j => j.Debit) : 0;
            var daily = window.GroupBy(x => x.Day).OrderBy(g => g.Key).Select(g => new
            {
                day = g.Key,
                expenses = g.Sum(x => Net(x, "Expense/")),
                income = -g.Sum(x => Net(x, "Income/")),
                collections = g.Sum(Collected),
                cash = g.SelectMany(e => e.Journal).Where(j => cash.Contains(j.Account)).Sum(j => j.Debit - j.Credit)
            }).ToArray();
            var terms = can("finance.reconcile") ? (await Events(w, branch).ToArrayAsync(ct)).Select(x => x.Decode()).ToArray() : [];
            var missing = terms.Where(x => x.Action is "assign" or "renew" && x.Term!.Plan.Currency == currency && !all.Any(f => f.Period == x.Operation)).Select(x => new { x.Operation, x.Member, x.Term!.Plan.Name, x.Term.Start, amount = x.Term.Plan.Price + x.Term.Joining - x.Term.Discount, cancelled = terms.Last(t => t.Term?.Id == x.Operation).Term!.Cancelled });
            var breakdown = trial.Where(j => j.account.StartsWith("Expense/", StringComparison.Ordinal)).Select(j => new { category = j.account[8..], amount = j.debit - j.credit });
            var comparison = new List<object>();
            if (reports && section == "Reports")
            {
                foreach (var id in branches)
                {
                    var range = id == branch ? window : (await History(w, id)).Where(x => x.Command.Currency == currency && (from == null || x.Day >= from) && (to == null || x.Day <= to)).ToArray();
                    comparison.Add(new { branch = id, collections = range.Sum(Collected), income = -range.Sum(x => Net(x, "Income/")), expenses = range.Sum(x => Net(x, "Expense/")) });
                }
            }
            var summary = new
            {
                daily,
                trial,
                breakdown,
                comparison,
                monthCollections = daily.Where(x => x.day.Month == today.Month && x.day.Year == today.Year).Sum(x => x.collections),
                todayCollections = daily.Where(x => x.day == today).Sum(x => x.collections),
                todayExpense = daily.Where(x => x.day == today).Sum(x => x.expenses),
                monthExpense = daily.Where(x => x.day.Month == today.Month && x.day.Year == today.Year).Sum(x => x.expenses),
                yearCollections = daily.Where(x => x.day.Year == today.Year).Sum(x => x.collections),
                netCash = daily.Sum(x => x.cash),
                income = daily.Sum(x => x.income),
                expenses = daily.Sum(x => x.expenses),
                pending = actions.Count(x => x.Entry!.Action is "draft" or "generate" && book.Last(x.Command.Operation)?.Entry?.Action == "submit"),
                unresolved = actions.Count(book.Unresolved)
            };
            return Results.Ok(new
            {
                today,
                version = book.Actions.Length,
                locked = book.Locked(today),
                registers,
                accounts = details ? accounts : [],
                categories = actions.Where(x => x.Entry!.Action == "category" && book.Active(x.Entry.Code!)).Select(x => x.Entry),
                missing,
                summary = reports ? summary : null,
                total = filtered.Length,
                items = filtered.Skip((index - 1) * 25).Take(25).Select(x => new { x.Command.Operation, x.Command.Reference, x.Day, x.Actor, x.At, action = x.Entry?.Action ?? x.Command.Action, x.Entry, x.Command.Amount, x.Journal, x.CashSession, state = book.Last(x.Command.Operation)?.Entry?.Action, unresolved = book.Unresolved(x) })
            });
        }, ct, "finance"));
    }
}
