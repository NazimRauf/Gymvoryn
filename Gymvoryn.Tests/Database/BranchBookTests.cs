using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Domain.Members;
using Gymvoryn.Domain.Common;
using Microsoft.EntityFrameworkCore;
using System.Net.Http.Json;
using System.Net;
using static Gymvoryn.Tests.Database.PostgresFixture;
using static Gymvoryn.Tests.Database.IdentityTestHost;
namespace Gymvoryn.Tests.Database;

public class BranchBookTests
{
    readonly Guid t = Guid.NewGuid(), b = Guid.NewGuid(), owner = Guid.NewGuid(), other = Guid.NewGuid();
    readonly DateOnly day = new(2026, 12, 29);
    readonly List<FinancialEvent> log = [];
    BranchBook Book => new(log.ToArray());
    Guid Add(string action, decimal amount = 0, string? code = null, string? kind = null, Guid? target = null, bool second = false, string account = "CASH", string currency = "PKR")
    {
        var c = new BranchCommand(Guid.NewGuid(), b, log.Count, action, currency, code, "Example", kind, account, "BANK", "RENT", amount, "Reason", "Test vendor", action == "transfer" ? "TR1" : null, target, owner, day);
        var row = Book.Decide(t, second ? other : owner, DateTimeOffset.UtcNow, day, c, "digest");
        Assert.Equal(row.Journal.Sum(x => x.Debit), row.Journal.Sum(x => x.Credit));
        log.Add(row); return c.Operation;
    }
    public BranchBookTests()
    {
        Add("account", code: "CASH", kind: "Cash"); Add("account", code: "BANK", kind: "Bank"); Add("opening", 500); Add("category", code: "RENT", kind: "Expense");
    }
    [Fact]
    public void ExpenseCycle()
    {
        var id = Add("draft", 100); Add("submit", target: id);
        Assert.Throws<BusinessRuleException>(() => Add("approve", target: id));
        Add("approve", target: id, second: true);
        var post = Add("post", target: id);
        Assert.Equal(400, Book.Balance("CASH", "PKR"));
        Assert.Throws<BusinessRuleException>(() => Add("post", target: id));
        Add("reverse", target: post);
        Assert.Equal(500, Book.Balance("CASH", "PKR"));
        Assert.Throws<BusinessRuleException>(() => Add("reverse", target: post));
    }
    [Fact]
    public void RecurrenceAndThreshold()
    {
        var schedule = Add("schedule", 20, "WEEK");
        Add("generate", target: schedule);
        Assert.Throws<BusinessRuleException>(() => Add("generate", target: schedule));
        Assert.Throws<BusinessRuleException>(() => Add("direct", 10));
        Add("policy", 20); Add("direct", 10);
        Assert.Throws<BusinessRuleException>(() => Add("direct", 21));
        Assert.Equal(490, Book.Balance("CASH", "PKR"));
    }
    [Fact]
    public void TransferAndPeriod()
    {
        var move = Add("transfer", 150);
        Assert.Equal(150, Book.Balance("BANK", "PKR")); Assert.Equal(350, Book.Balance("CASH", "PKR"));
        Assert.Throws<BusinessRuleException>(() => Add("transfer", 400));
        Assert.Throws<BusinessRuleException>(() => Add("transfer", 1, currency: "USD"));
        Add("lock", kind: "month");
        Assert.Throws<BusinessRuleException>(() => Add("reverse", target: move));
        Add("unlock", kind: "month"); Add("reverse", target: move);
        Assert.Equal(500, Book.Balance("CASH", "PKR"));
    }
    [Theory]
    [InlineData(490)]
    [InlineData(510)]
    public void Variance(int actual)
    {
        Add("register", code: "R1");
        var id = Add("open", 500, "R1");
        Assert.Throws<BusinessRuleException>(() => Add("open", 500, "R1"));
        var close = Add("close", actual, target: id);
        Assert.Equal(actual - 500, log.Last().Entry!.Difference);
        Assert.Throws<BusinessRuleException>(() => Add("resolve", target: close));
        Assert.Throws<BusinessRuleException>(() => Add("open", actual, "R1"));
        Add("dispute", target: close, second: true);
        Add("resolve", target: close, second: true);
        Assert.Equal(actual, Book.Balance("CASH", "PKR"));
        Add("open", actual, "R1");
        Assert.DoesNotContain(log, Book.Unresolved);
    }
}
public sealed partial class PostgresTests
{
    [PostgresFact]
    public async Task BranchBookPosting()
    {
        await using var admin = await Start(platformFixture: fixture);
        var (_, t, b) = await ActivationAdmin(admin);
        await admin.Post<Gymvoryn.Billing.Plan>(Platform + "/billing/plans", ExamplePlan() with { Code = "BOOK", Features = ["finance", "members", "memberships"] });
        await admin.Post<Gymvoryn.Billing.Statement>(Platform + "/billing/accounts/" + t, new Gymvoryn.Billing.Command("trial", Guid.NewGuid(), 0, Monthly() with { Code = "BOOK" }));
        await admin.Post<object>(Platform + "/licenses/" + t, new LicenseControl(0, "policy", Policy: new(2, 20, 0, true, true, 2, ["finance", "members", "memberships"])));
        await using var h = await Start(platformFixture: fixture);
        var owner = await h.Owner(t);
        await h.LoginAs(owner);
        const string url = Gym + "/gym/finance/operations";
        var account = new BranchCommand(Guid.NewGuid(), b, 0, "account", Code: "DRAWER", Name: "Front", Kind: "Cash");
        await h.Post<FinancialEvent>(url, account);
        await h.Post<FinancialEvent>(url, account);
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync(url, account with { Name = "Other" })).StatusCode);
        await h.Post<FinancialEvent>(url, new BranchCommand(Guid.NewGuid(), b, 1, "register", Account: "DRAWER", Code: "R", Name: "Desk", Cashier: owner.Id));
        var open = new BranchCommand(Guid.NewGuid(), b, 2, "open", Code: "R");
        var race = await Task.WhenAll(h.Client.PostAsJsonAsync(url, open), h.Client.PostAsJsonAsync(url, open with { Operation = Guid.NewGuid() }));
        Assert.Single(race, x => x.StatusCode == HttpStatusCode.Conflict);
        var session = (await race.Single(x => x.IsSuccessStatusCode).Content.ReadFromJsonAsync<FinancialEvent>())!.Command.Operation;
        await h.Post<FinancialEvent>(url, new BranchCommand(Guid.NewGuid(), b, 3, "category", Code: "PT", Name: "Coaching", Kind: "Income"));
        await h.Post<FinancialEvent>(url, new BranchCommand(Guid.NewGuid(), b, 4, "income", Account: "DRAWER", Amount: 100, Payee: "Example", Category: "PT", Description: "Training"));
        var close = new BranchCommand(Guid.NewGuid(), b, 5, "close", Target: session, Amount: 100);
        await h.Post<FinancialEvent>(url, close);
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync(url, close with { Operation = Guid.NewGuid() })).StatusCode);
        var path = url + "?currency=PKR&branch=";
        var report = await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(path + b);
        Assert.Equal(100, report.GetProperty("summary").GetProperty("income").GetDecimal());
        Assert.Equal(100, report.GetProperty("summary").GetProperty("netCash").GetDecimal());
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync(path + Guid.NewGuid())).StatusCode);
        Assert.False((await admin.Client.GetAsync(path + b)).IsSuccessStatusCode);
        var member = MemberRegistration(b);
        await h.Post<object>(Gym + "/gym/members", member);
        var plan = MembershipTests.Plan(b);
        var package = await h.Post<TermEvent>(Gym + "/gym/memberships", new TermCommand(Guid.NewGuid(), b, "package", 0, Plan: plan));
        var day = DateOnly.FromDateTime(h.Clock.Value.UtcDateTime).AddDays(-40);
        var period = MembershipPeriod.Assign(Guid.NewGuid(), plan, day, day, 0, null);
        await using var db = Create(t);
        await db.ExecuteAsync(async ct => await MemberApi.Append(new IdentityWork(db, t, Guid.NewGuid(), ct), new TermEvent(t, b, period.Id, member.Id.ToString(), 1, owner.Id, h.Clock.Value, "assign", "synthetic", member.Id, null, package.Operation, period, null)));
        var preview = await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(path + b);
        Assert.Equal(1, preview.GetProperty("missing").GetArrayLength());
        var recovery = new BranchCommand(period.Id, b, 6, "recover", Amount: 110, Target: period.Id);
        await h.Post<object>(url, recovery); await h.Post<object>(url, recovery);
        Assert.Equal(0, (await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(path + b)).GetProperty("missing").GetArrayLength());
    }
}
