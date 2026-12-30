using Gymvoryn.Domain.Members;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System.Text.Json;
namespace Gymvoryn.Infrastructure.Identity;

internal sealed record FeeRow(long Revision, string Data)
{
    public FinancialEvent Decode() => JsonSerializer.Deserialize<FinancialEvent>(Data, MemberApi.Json) ?? throw new InvalidInput();
}
internal static partial class MemberApi
{
    internal static IQueryable<FeeRow> Fees(IdentityWork w, Guid branch, long after = 0) => w.Db.Database.SqlQuery<FeeRow>($"""
 SELECT revision AS "Revision",data::text AS "Data" FROM public.member_finance
 WHERE branch={branch} AND revision>{after}
 """).OrderBy(x => x.Revision);
    private static async Task<FinancialEvent[]> History(IdentityWork w, Guid branch) =>
    (await Fees(w, branch).ToArrayAsync(w.Ct)).Select(x => x.Decode()).ToArray();
    internal static async Task InsertFee(IdentityWork w, FinancialEvent e, long? revision = null)
    {
        var c = e.Command;
        Guid? owner = e.Entry == null ? c.Member : null;
        var json = JsonSerializer.Serialize(e, Json);
        if (revision == null) await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.member_finance(tenant,branch,operation,member,version,period,source,reference,business_day,currency,amount,data)
 VALUES({w.Scope},{c.Branch},{c.Operation},{owner},{e.Version},{e.Period},{c.Source},{c.Reference},{e.Day},{c.Currency},{c.Amount},{json}::jsonb)
 """, w.Ct);
        else await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.member_finance(tenant,branch,operation,member,version,period,source,reference,business_day,currency,amount,data,revision)
 VALUES({w.Scope},{c.Branch},{c.Operation},{owner},{e.Version},{e.Period},{c.Source},{c.Reference},{e.Day},{c.Currency},{c.Amount},{json}::jsonb,{revision})
 """, w.Ct);
    }
    internal static async Task<Dictionary<Guid, InvoiceBalance>> Settled(IdentityWork w, Guid branch, Guid member, DateOnly today)
    {
        var book = new MemberLedger((await History(w, branch)).Where(e => e.Command.Member == member));
        return book.Invoices(today).Where(i => i.Document.Period.HasValue).ToDictionary(i => i.Document.Period!.Value);
    }
    private static Task LockFees(IdentityWork w) => w.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({w.Scope.ToString()},913))", w.Ct);
    private static async Task BillTerm(IdentityWork w, TermEvent assignment, DateOnly day, string? recoveryDigest = null)
    {
        await LockFees(w);
        var term = assignment.Term!;
        var member = assignment.Member!.Value;
        var branchRows = await History(w, assignment.Branch);
        if (new BranchBook(branchRows).Locked(day)) throw new PeriodClosed();
        var history = branchRows.Where(x => x.Command.Member == member).ToArray();
        var input = new FeeCommand(term.Id, assignment.Branch, member, history.Length, "invoice", term.Plan.Currency,
        Lines: [new(term.Plan.Name, term.Plan.Price), new("Admission", term.Joining)], Discount: term.Discount, Due: recoveryDigest == null ? term.Start.AddDays(term.Plan.Settlement?.DueDays ?? 0) : day,
        Reason: "Approved membership terms");
        FinancialEvent result;
        try { result = new MemberLedger(history).Post(w.Scope, assignment.Actor, assignment.At, day, input, recoveryDigest ?? Hash(input), term); }
        catch (Gymvoryn.Domain.Common.BusinessRuleException ex) { throw new InvalidOperationException("Billing transaction aborted", ex); }
        await InsertFee(w, result);
        w.Record("finance.invoice", term.Id);
    }
    private static void MapFinance(WebApplication app)
    {
        MapBook(app);
        MapAttendance(app);
        MapAccess(app);
        var root = app.MapGroup("/api/v1/gym/finance").WithMetadata(new Realm(false)).RequireAuthorization("finance.view");
        root.MapPost("", (FeeCommand input, IdentityStore store, RequestIdentity identity, TimeProvider clock, IConfiguration config, CancellationToken ct) =>
        Run(store, identity, clock, true, async (w, p, branches) =>
        {
            var action = input.Action switch { "invoice" => "create", "payment" or "allocate" => "collect", "verify" or "verifyAdvance" or "reject" => "verify", "reverse" => "reverse", "refund" => "refund", "credit" => "approve", _ => throw new InvalidInput() };
            if (input.Action == "verifyAdvance" && !p.Permissions.Contains("finance.reconcile") || !branches.Contains(input.Branch) || !p.Permissions.Contains("finance." + action) ||
     (input.Percent != 0 || input.Discount != 0) && !p.Permissions.Contains("finance.discount")) throw new AccessDenied();
            await LockFees(w);
            var member = await Get(w, input.Member, [input.Branch]);
            var history = (await History(w, input.Branch)).Where(x => x.Command.Member == member.Id).ToArray();
            var digest = Hash(input);
            var prior = history.SingleOrDefault(x => x.Command.Operation == input.Operation);
            if (prior != null) return prior.Actor == p.UserId && prior.Digest == digest ? prior : throw new DbUpdateConcurrencyException();
            if (input.Expected != history.Length || await w.Db.Database.SqlQuery<bool>($"""
 SELECT EXISTS(SELECT FROM public.member_finance WHERE operation={input.Operation} OR reference={input.Reference?.ToUpperInvariant()}) AS "Value"
 """).SingleAsync(ct)) throw new DbUpdateConcurrencyException();
            var now = clock.GetUtcNow();
            var day = DateOnly.FromDateTime(await LocalTime(w, now));
            var result = new MemberLedger(history).Post(w.Scope, p.UserId, now, day, input, digest, postCash: config.GetValue<bool>("GymFinance:CashPosting") && p.Permissions.Contains("finance.approve"));
            if (input.Action == "invoice" && result.Command.Discount > config.GetValue<decimal>("GymFinance:DiscountApprovalThreshold", 0) && !p.Permissions.Contains("finance.approve")) throw new AccessDenied();
            result = new BranchBook(await History(w, input.Branch)).LinkMember(result);
            await InsertFee(w, result);
            w.Record("finance." + input.Action, input.Operation);
            return result;
        }, ct, "finance"));
        root.MapGet("", (Guid branch, Guid? member, int? page, string? search, bool? export, DateOnly? from, DateOnly? to, string? method,
        IdentityStore store, RequestIdentity identity, TimeProvider clock, CancellationToken ct) =>
        Run(store, identity, clock, false, async (w, p, branches) =>
        {
            if (!branches.Contains(branch) || export == true && !p.Permissions.Contains("finance.export")) throw new AccessDenied();
            var index = page ?? 1;
            if (index is < 1 or > 50000 || search?.Length > 80 || method?.Length > 20 || from > to) throw new InvalidInput();
            var today = DateOnly.FromDateTime(await LocalTime(w, clock.GetUtcNow()));
            var all = (await History(w, branch)).Where(x => x.Entry == null).ToArray();
            var rows = await Rows(w).Where(x => x.Branch == branch).ToArrayAsync(ct);
            var names = rows.Select(x => x.Decode()).Where(x => member == null || x.Id == member).Where(x => string.IsNullOrWhiteSpace(search) ||
     x.Number.Contains(search, StringComparison.OrdinalIgnoreCase) || x.Profile.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
     .OrderBy(x => x.Profile.Name).ThenBy(x => x.Id).Select(x => new { x.Id, x.Number, x.Profile.Name }).ToArray();
            if (member != null && names.Length == 0) throw new MissingGym();
            var entries = all.Where(x => member == null || x.Command.Member == member).ToArray();
            var ledger = new MemberLedger(entries);
            var invoices = ledger.Invoices(today);
            var payments = ledger.Payments();
            var metrics = entries.Select(e => e.Command.Currency).Distinct().Select(currency =>
            {
                var bills = invoices.Where(i => i.Document.Command.Currency == currency).ToArray();
                var paid = payments.Where(i => i.Document.Command.Currency == currency).ToArray();
                var posted = paid.Where(i => i.Posted != null).ToArray();
                return new
                {
                    currency,
                    invoiced = bills.Sum(x => x.Document.Command.Amount),
                    outstanding = bills.Sum(x => x.Outstanding),
                    overdue = bills.Where(x => x.Document.Command.Due < today).Sum(x => x.Outstanding),
                    aging = new[] { 1, 31, 61, 91 }.Select(min => new { min, amount = bills.Where(i => today.DayNumber - i.Document.Command.Due!.Value.DayNumber >= min && (min == 91 || today.DayNumber - i.Document.Command.Due!.Value.DayNumber < min + 30)).Sum(x => x.Outstanding) }),
                    pending = paid.Where(x => x.Status == "Pending").Sum(x => x.Document.Command.Amount),
                    collected = posted.Sum(x => x.Document.Command.Amount),
                    today = posted.Where(x => x.Posted == today).Sum(x => x.Document.Command.Amount),
                    month = posted.Where(x => x.Posted >= new DateOnly(today.Year, today.Month, 1)).Sum(x => x.Document.Command.Amount),
                    methods = posted.GroupBy(x => x.Document.Command.Method!).ToDictionary(g => g.Key, g => g.Sum(x => x.Document.Command.Amount)),
                    advances = paid.Sum(x => x.Advance),
                    refunded = paid.Sum(x => x.Refunded)
                };
            }).ToArray();
            var skip = (index - 1) * 20;
            var ids = names.Select(x => x.Id).ToHashSet();
            bool Match(FinancialEvent e) => ids.Contains(e.Command.Member) && (from == null || e.Day >= from) && (to == null || e.Day <= to);
            var billsView = invoices.Where(i => Match(i.Document)).Reverse().ToArray();
            var paymentDetails = payments.Select(x => new
            {
                x.Document,
                x.Status,
                x.Advance,
                x.Refunded,
                x.Applied,
                x.Posted,
                conflict = x.Status == "Pending" && (x.Document.Command.Allocations ?? []).Any(a => invoices.Single(i => i.Document.Command.Operation == a.Invoice).Outstanding < a.Amount),
                balances = invoices.Where(i => x.Applied.Any(a => a.Invoice == i.Document.Command.Operation)).Select(i => new { i.Document.Number, i.Outstanding, i.Document.Start, i.Document.End, i.Document.Command.Lines })
            });
            var paymentsView = paymentDetails.Where(i => Match(i.Document) && (method == null || i.Document.Command.Method == method)).Reverse().ToArray();
            var statement = entries.Where(Match).Reverse().ToArray();
            if (export == true) w.Record("finance.export");
            var gym = await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_Name" AS "Value" FROM public."Tenants" """).SingleAsync(ct);
            return new
            {
                gym,
                today,
                version = entries.Length,
                metrics,
                people = names.Skip(skip).Take(20),
                invoices = billsView.Skip(skip).Take(20),
                payments = paymentsView.Skip(skip).Take(20),
                history = p.Permissions.Contains("finance.statement") ? statement.Skip(skip).Take(20) : [],
                more = new[] { names.Length, billsView.Length, paymentsView.Length, statement.Length }.Max() > skip + 20
            };
        }, ct, "finance"));
    }
}
