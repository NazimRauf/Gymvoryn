using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Domain.Members;
using Gymvoryn.Domain.Common;
using Microsoft.EntityFrameworkCore;
using System.Net.Http.Json;
using System.Net;
using static Gymvoryn.Tests.Database.PostgresFixture;
using static Gymvoryn.Tests.Database.IdentityTestHost;
namespace Gymvoryn.Tests.Database;

public class FinanceTests
{
    private readonly Guid tenant = Guid.NewGuid(), branch = Guid.NewGuid(), member = Guid.NewGuid(), collector = Guid.NewGuid(), checker = Guid.NewGuid();
    private readonly List<FinancialEvent> history = [];
    private readonly DateOnly day = new(2026, 12, 29);
    private FeeCommand Command(string action, decimal amount = 0, Guid? source = null, params FeeAllocation[] items) =>
    new(Guid.NewGuid(), branch, member, history.Count, action, Amount: amount, Source: source, Allocations: items, Reason: "Synthetic");
    private MemberLedger Book => new(history);
    private Guid Post(FeeCommand c, bool approve = false, bool cash = false)
    {
        var row = Book.Post(tenant, approve ? checker : collector, DateTimeOffset.UtcNow, day, c, "test", postCash: cash);
        Assert.Equal(row.Journal.Sum(j => j.Debit), row.Journal.Sum(j => j.Credit));
        history.Add(row);
        return c.Operation;
    }
    private Guid Bill(decimal n) => Post(Command("invoice") with { Lines = [new("Service", n)], Due = day });
    [Fact]
    public void PartialAdvanceAndCompensation()
    {
        var first = Bill(100); var second = Bill(80);
        var id = Post(Command("payment", 140, null, new FeeAllocation(first, 50), new FeeAllocation(second, 60)) with { Method = "Bank", Reference = "TEST-1" });
        Assert.Equal(180, Book.Invoices(day).Sum(x => x.Outstanding));
        Assert.Throws<BusinessRuleException>(() => Post(Command("verify", 0, id)));
        Post(Command("verify", 0, id), true);
        Assert.Equal(30, Book.Payments().Single().Advance);
        Assert.Equal("PartiallyPaid", Book.Invoices(day)[0].Status);
        Post(Command("allocate", 20, id, new FeeAllocation(second, 20)));
        Assert.Equal("Paid", Book.Invoices(day)[1].Status);
        Assert.Throws<BusinessRuleException>(() => Post(Command("refund", 11, id), true));
        Post(Command("refund", 10, id), true);
        Post(Command("refund", 15, id, new FeeAllocation(first, 15)), true);
        Assert.Equal(65, Book.Invoices(day)[0].Outstanding);
        Assert.Equal(25, Book.Payments().Single().Refunded);
        Assert.Throws<BusinessRuleException>(() => Post(Command("refund", 40, id, new FeeAllocation(first, 40)), true));
        Assert.Equal(140, history.SelectMany(x => x.Journal).Where(x => x.Account == "Collections").Sum(x => x.Debit));
    }
    [Fact]
    public void PendingConflictBecomesVerifiedAdvanceOnlyAfterReview()
    {
        var id = Bill(50);
        var pending = Post(Command("payment", 50, null, new FeeAllocation(id, 50)) with { Method = "Bank", Reference = "TEST2" });
        Post(Command("payment", 50, null, new FeeAllocation(id, 50)) with { Method = "Cash" }, cash: true);
        Assert.Throws<BusinessRuleException>(() => Post(Command("verify", 0, pending), true));
        Post(Command("verifyAdvance", 0, pending), true);
        Assert.Equal(50, Book.Payments()[0].Advance);
        Assert.Equal(0, Book.Invoices(day)[0].Outstanding);
        Assert.Throws<BusinessRuleException>(() => Post(Command("verifyAdvance", 0, pending), true));
    }
    [Fact]
    public void PaymentEligibility()
    {
        var plan = MembershipTests.Plan(branch) with { RequireSettlement = true };
        var term = MembershipPeriod.Assign(Guid.NewGuid(), plan, day, day, 0, null);
        var c = Command("invoice") with { Lines = [new("Term", 100)], Due = day };
        history.Add(Book.Post(tenant, collector, DateTimeOffset.UtcNow, day, c, "fee", term));
        var full = new SettlementPolicy(0, 0, 0, 0);
        var id = Post(Command("payment", 60, null, new FeeAllocation(c.Operation, 60)) with { Method = "Cash" });
        Assert.False(full.Satisfied(Book.Invoices(day)[0], day));
        Post(Command("verify", 0, id), true);
        Assert.True((full with { MinimumPaid = 60 }).Satisfied(Book.Invoices(day)[0], day));
        Assert.False(full.Satisfied(Book.Invoices(day)[0], day));
        Post(Command("payment", 40, null, new FeeAllocation(c.Operation, 40)) with { Method = "Cash" }, cash: true);
        Assert.True(full.Satisfied(Book.Invoices(day)[0], day));
        Post(Command("refund", 1, id, new FeeAllocation(c.Operation, 1)), true);
        Assert.False(full.Satisfied(Book.Invoices(day)[0], day));
    }
    [Fact]
    public void PrecisionAndDiscount()
    {
        Assert.Equal(0.02m, MemberLedger.Discount(0.05m, 0, 50));
        Assert.Equal(0.04m, MemberLedger.Discount(0.07m, 0, 50));
        Assert.Throws<BusinessRuleException>(() => Bill(1.001m));
        Assert.Throws<BusinessRuleException>(() => MemberLedger.Discount(1, 2, 0));
        Post(Command("invoice") with { Lines = [new("Admission", 20), new("Term", 100)], Discount = 20, Tax = 3, Due = day });
        Assert.Equal(103, Book.Invoices(day)[0].Outstanding);
        Assert.Equal("Overdue", Book.Invoices(day.AddDays(1))[0].Status);
    }
    [Fact]
    public void CashAndReversal()
    {
        var bill = Bill(75);
        var id = Post(Command("payment", 80, null, new FeeAllocation(bill, 75)) with { Method = "Cash" }, cash: true);
        Assert.Equal(5, Book.Payments().Single().Advance);
        Assert.Throws<BusinessRuleException>(() => Post(Command("verify", 0, id), true));
        Post(Command("reverse", 80, id, new FeeAllocation(bill, 75)), true);
        Assert.Equal(75, Book.Invoices(day)[0].Outstanding);
        Assert.Throws<BusinessRuleException>(() => Post(Command("reverse", 80, id, new FeeAllocation(bill, 75)), true));
        Post(Command("credit", 75, bill), true);
        Assert.Equal("Credited", Book.Invoices(day)[0].Status);
    }
    [Fact]
    public void UnverifiedCannotSettle()
    {
        var invoice = Bill(20);
        var id = Post(Command("payment", 20, null, new FeeAllocation(invoice, 20)) with { Method = "Cash" });
        Post(Command("reject", 0, id), true);
        Assert.Throws<BusinessRuleException>(() => Post(Command("verify", 0, id), true));
        Assert.Equal(20, Book.Invoices(day)[0].Outstanding);
        Assert.Throws<BusinessRuleException>(() => Post(Command("payment", 25, null, new FeeAllocation(invoice, 25)) with { Method = "Cash" }));
    }
}

public sealed partial class PostgresTests
{
    [PostgresFact]
    public async Task FinancePosting()
    {
        await using var admin = await Start(platformFixture: fixture);
        var (_, t, b) = await ActivationAdmin(admin);
        await admin.Post<Gymvoryn.Billing.Plan>(Platform + "/billing/plans", ExamplePlan() with { Code = "FEE", Features = ["finance", "members", "staff", "memberships"] });
        await admin.Post<Gymvoryn.Billing.Statement>(Platform + "/billing/accounts/" + t, new Gymvoryn.Billing.Command("trial", Guid.NewGuid(), 0, Monthly() with { Code = "FEE" }));
        await admin.Post<object>(Platform + "/licenses/" + t, new LicenseControl(0, "policy", Policy: new(2, 20, 0, true, true, 2, ["finance", "members", "staff", "memberships"])));
        await using var h = await Start(platformFixture: fixture);
        var owner = await h.LoginAs(await h.Owner(t));
        const string url = Gym + "/gym/finance";
        var m = MemberRegistration(b);
        await h.Post<object>(Gym + "/gym/members", m);
        var login = Credentials.Random();
        var invite = await h.Post<Invitation>(Gym + "/users", new Invite(login, "Test cashier", "Receptionist"));
        var staff = await h.Activate(t, login, invite);
        h.Bearer(owner.AccessToken);
        (await h.Client.PutAsync(Gym + "/users/" + staff.Id + "/branches/" + b + "?enabled=true", null)).EnsureSuccessStatusCode();
        await using var cashier = await Start(platformFixture: fixture);
        await cashier.LoginAs(staff);
        var path = url + "?branch=" + b + "&member=" + m.Id;
        var today = DateOnly.FromDateTime(h.Clock.Value.UtcDateTime);
        var bill = new FeeCommand(Guid.NewGuid(), b, m.Id, 0, "invoice", Lines: [new("Test", 100)], Due: today.AddDays(3));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.PostAsJsonAsync(url, bill with { Discount = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.GetAsync(path + "&export=true")).StatusCode);
        await h.Post<object>(url, bill);
        await h.Post<object>(url, bill);
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync(url, bill with { Tax = 1 })).StatusCode);
        var pay = new FeeCommand(Guid.NewGuid(), b, m.Id, 1, "payment", Amount: 100, Method: "Bank", Reference: "TESTBANK", Allocations: [new(bill.Operation, 100)]);
        var calls = await Task.WhenAll(cashier.Client.PostAsJsonAsync(url, pay), cashier.Client.PostAsJsonAsync(url, pay with { Operation = Guid.NewGuid(), Reference = "TEST2" }));
        Assert.Single(calls, x => x.IsSuccessStatusCode);
        Assert.Single(calls, x => x.StatusCode == HttpStatusCode.Conflict);
        var winning = calls[0].IsSuccessStatusCode ? pay : (await calls[1].Content.ReadFromJsonAsync<FinancialEvent>())!.Command;
        await cashier.Post<object>(url, winning);
        var verify = new FeeCommand(Guid.NewGuid(), b, m.Id, 2, "verify", Source: winning.Operation);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.PostAsJsonAsync(url, verify)).StatusCode);
        await h.Post<object>(url, verify);
        var summary = await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(path);
        Assert.Equal(0, summary.GetProperty("metrics")[0].GetProperty("outstanding").GetDecimal());
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync(url + "?branch=" + Guid.NewGuid())).StatusCode);
        Assert.False((await admin.Client.GetAsync(path)).IsSuccessStatusCode);
        var refund = new FeeCommand(Guid.NewGuid(), b, m.Id, 3, "refund", Amount: 25, Source: winning.Operation,
            Allocations: [new(bill.Operation,25)], Reason:"Synthetic correction");
        await h.Post<object>(url, refund);
        await h.Post<object>(url, refund);
        Assert.Equal(HttpStatusCode.Conflict,(await h.Client.PostAsJsonAsync(url,refund with {Amount=26})).StatusCode);
        var corrected=await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(path);
        Assert.Equal(25,corrected.GetProperty("metrics")[0].GetProperty("outstanding").GetDecimal());
        Assert.Equal(25,corrected.GetProperty("metrics")[0].GetProperty("refunded").GetDecimal());
        Assert.Equal(HttpStatusCode.Conflict,(await cashier.Client.PostAsJsonAsync(url,winning with {Operation=Guid.NewGuid(),Expected=4})).StatusCode);
        await using var other = Create(await NewGym());
        await other.ExecuteAsync(async ct => Assert.Empty(await other.Database.SqlQueryRaw<Guid>("SELECT operation FROM public.member_finance").ToArrayAsync(ct)));
        await using var db = Create(t);
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.ExecuteAsync(async ct => await db.Database.ExecuteSqlRawAsync("DELETE FROM public.member_finance", ct)));
    }
}
