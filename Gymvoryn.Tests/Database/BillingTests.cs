using Gymvoryn.Billing;
using Gymvoryn.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Json;
using static Gymvoryn.Tests.Database.IdentityTestHost;
using static Gymvoryn.Tests.Database.PostgresFixture;
namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests
{
    private static Plan ExamplePlan() => new("TEST", 1, "Synthetic", "Fixture", "PKR", 100, 1000, 7, 2, 2, 3, 4, 5, ["reports"], true);
    private static Terms Monthly() => new("TEST", 1, false, 5, 2, false);
    [Fact]
    public void PaidRenewalUsesAgreedVersionAndKeepsHistory()
    {
        var id = Guid.NewGuid();
        var now = new DateTimeOffset(2028, 1, 31, 0, 0, 0, TimeSpan.Zero);
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        var history = new List<Entry>();
        Ledger State() => new(id, "Gym", history.ToArray());
        var first = new Command("assign", Guid.NewGuid(), 0, Monthly());
        history.Add(State().Decide(first, id, now, ExamplePlan()));
        var payment = new Command("record", Guid.NewGuid(), 1, Invoice: first.Key, Amount: 100, Currency: "PKR", Reference: "wire", Method: "Bank transfer", Date: day);
        history.Add(State().Decide(payment, id, now));
        Assert.Null(State().Read(day).Entitlement);
        history.Add(State().Decide(new("verify", Guid.NewGuid(), 2, Invoice: first.Key, Payment: payment.Key), id, now));
        var totals = System.Text.Json.JsonSerializer.SerializeToElement(CommercialApi.Summary([State().Read(day)], day));
        var amounts = totals.GetProperty("currencies")[0];
        Assert.Equal(1200, amounts.GetProperty("arr").GetDecimal());
        Assert.Equal(100, amounts.GetProperty("mrr").GetDecimal());
        Assert.Equal(100, amounts.GetProperty("collected").GetDecimal());
        var plan=Assert.Single(totals.GetProperty("planDistribution").EnumerateArray());
        Assert.Equal("TEST",plan.GetProperty("code").GetString());
        Assert.Equal(1,plan.GetProperty("total").GetInt32());
        Assert.Equal(1,plan.GetProperty("active").GetInt32());
        history.Add(State().Decide(new("suspend", Guid.NewGuid(), 3), id, now));
        Assert.Null(State().Read(day).Entitlement);
        history.Add(State().Decide(new("resume", Guid.NewGuid(), 4), id, now));
        history.Add(State().Decide(new("renew", Guid.NewGuid(), 5), id, now));
        Assert.Equal(new DateOnly(2028, 3, 31), State().Read(day).Next!.End);
        Assert.Throws<BillingRule>(() => State().Decide(new("renew", Guid.NewGuid(), 6), id, now));
        Assert.Equal("GracePeriod", State().Read(day.AddMonths(1).AddDays(1)).Status);
        Assert.Equal(2, State().Read(day).Invoices.Length);
    }

    [Fact]
    public void PlatformMrrIncludesActiveCurrenciesWithoutInvoiceRows()
    {
        var day=new DateOnly(2028,1,31);
        var plan=new Plan("USD",1,"Platform","Fixture","USD",80m,800m,0,2,3,4,5,6,["reports"],true);
        var terms=new Terms("USD",1,false,5,2,false);
        var period=new Period(Guid.NewGuid(),plan,terms,day,0,day,day.AddMonths(1),false);
        var tenant=Guid.NewGuid();
        var state=new Statement(tenant,"Fixture",1,"Active",period,null,
            new Entitlement(tenant,period.Subscription,1,plan,day,period.End),[],[]);

        var summary=System.Text.Json.JsonSerializer.SerializeToElement(CommercialApi.Summary([state],day));
        var currency=Assert.Single(summary.GetProperty("currencies").EnumerateArray());
        Assert.Equal("USD",currency.GetProperty("currency").GetString());
        Assert.Equal(80m,currency.GetProperty("mrr").GetDecimal());
        Assert.Equal(960m,currency.GetProperty("arr").GetDecimal());
        Assert.Equal(0m,currency.GetProperty("collected").GetDecimal());
        Assert.Equal("USD",Assert.Single(summary.GetProperty("planDistribution").EnumerateArray()).GetProperty("code").GetString());
    }

    [PostgresFact]
    public async Task AutomaticBillingCreatesOneUnpaidRenewal()
    {
        await using var h = await Start(platformFixture: fixture);
        var tenant = await NewGym();
        await h.LoginAs(fixture.ConsoleRoot ??= await h.Owner(null));
        var path = Platform + "/billing/";
        await h.Post<Plan>(path + "plans", ExamplePlan() with { Code = "AUTO" });
        var terms = Monthly() with { Code = "AUTO", Auto = true, Lead = 7 };
        await h.Post<Statement>(path + "accounts/" + tenant, new Command("trial", Guid.NewGuid(), 0, terms));
        var connection = Environment.GetEnvironmentVariable("GYM_TEST_CONSOLE")!;
        var store = new IdentityStore(new StoreSettings(false, Connection(false), connection));
        await Task.WhenAll(CommercialApi.Renew(store, h.Clock, default), CommercialApi.Renew(store, h.Clock, default));
        await CommercialApi.Renew(store, h.Clock, default);
        await using var gym = await Start();
        await gym.LoginAs(await gym.Owner(tenant));
        var state = (await gym.Client.GetFromJsonAsync<Statement>(Gym + "/gym/subscription"))!;
        Assert.Equal("Trial", state.Status);
        Assert.Equal(100, Assert.Single(state.Invoices).Due);
        Assert.Equal(2, state.Version);
        var denied = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Sql(connection, "DELETE FROM public.saas_entries WHERE tenant=$1", tenant));
        Assert.Equal("42501", denied.SqlState);
    }

    [Theory]
    [InlineData("2024-01-31", false, 1, "2024-02-29")]
    [InlineData("2024-01-31", false, 2, "2024-03-31")]
    [InlineData("2024-02-29", true, 1, "2025-02-28")]
    [InlineData("2024-02-29", true, 4, "2028-02-29")]
    public void CommercialDates(string start, bool annual, int index, string end) =>
    Assert.Equal(DateOnly.Parse(end), Ledger.Boundary(DateOnly.Parse(start), annual, index));

    [Fact]
    public void TrialAndEntitlements()
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var date = DateOnly.FromDateTime(now.UtcDateTime);
        var trial = new Ledger(id, "Test", []).Decide(new("trial", Guid.NewGuid(), 0, Monthly()), id, now, ExamplePlan());
        var ledger = new Ledger(id, "Test", [trial]);
        Assert.True(ledger.Read(date).Entitlement!.Allows("reports", date));
        Assert.Null(ledger.Read(date.AddDays(7)).Entitlement);
        Assert.Equal("Expired", ledger.Read(date.AddDays(12)).Status);
        Assert.Throws<BillingRule>(() => ledger.Decide(new("trial", Guid.NewGuid(), 1, Monthly()), id, now, ExamplePlan()));
    }
    [Fact]
    public void CommercialAnnualDiscountAndTax()
    {
        var id = Guid.NewGuid();
        var ledger = new Ledger(id, "Test", []);
        var terms = Monthly() with { Annual = true, Percent = 10, Tax = 5 };
        var row = ledger.Decide(new("assign", Guid.NewGuid(), 0, terms), id, DateTimeOffset.UtcNow, ExamplePlan());
        Assert.Equal(945, row.Invoice!.Line.Total);
        Assert.Equal(1050, Ledger.Price(row.Period! with { Terms = terms with { Until = DateOnly.MinValue } }).Total);
        Assert.Throws<BillingRule>(() => Ledger.Price(row.Period! with { Terms = terms with { Fixed = 1 } }));
    }
    [PostgresFact]
    public async Task BillingConcurrencyAndIsolation()
    {
        await using var h = await Start(platformFixture: fixture);
        var tenant = await NewGym();
        var root = Platform + "/billing";
        var path = root + "/accounts/" + tenant;
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.GetAsync(root + "/plans")).StatusCode);
        await h.LoginAs(fixture.ConsoleRoot ??= await h.Owner(null));
        var plan = ExamplePlan();
        await h.Post<Plan>(root + "/plans", plan);
        var op = new Command("assign", Guid.NewGuid(), 0, Monthly());
        var s = await h.Post<Statement>(path, op);
        Assert.Equal("Pending", s.Status);
        Assert.Null(s.Entitlement);
        Assert.Single((await h.Post<Statement>(path, op)).Invoices);
        await h.Post<Plan>(root + "/plans", plan with { Version = 2, Monthly = 200 });
        var invoice = s.Invoices.Single().Invoice;
        var record = new Command("record", Guid.NewGuid(), 1, Invoice: invoice.Id, Amount: 60, Currency: "PKR", Reference: "A", Method: "Cash", Date: invoice.Issued);
        var results = await Task.WhenAll(h.Client.PostAsJsonAsync(path, record), h.Client.PostAsJsonAsync(path, record with { Key = Guid.NewGuid(), Reference = "B" }));
        Assert.Single(results, r => r.IsSuccessStatusCode);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        s = (await results.Single(r => r.IsSuccessStatusCode).Content.ReadFromJsonAsync<Statement>())!;
        var payment = s.History.Last().Request;
        Assert.Equal(2, (await h.Post<Statement>(path, payment)).Version);
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PostAsJsonAsync(path, payment with { Expected = 2, Key = Guid.NewGuid(), Amount = 1 })).StatusCode);
        async Task<Statement> Act(string action, Guid? target = null, decimal amount = 0, string? reference = null) =>
        await h.Post<Statement>(path, new Command(action, Guid.NewGuid(), s.Version, Invoice: invoice.Id, Payment: target, Amount: amount, Currency: "PKR", Reference: reference));
        s = await Act("verify", payment.Key);
        Assert.Equal(40, s.Invoices.Single().Due);
        Assert.Null(s.Entitlement);
        s = await Act("credit", amount: 40, reference: "C");
        Assert.Equal("Active", s.Status);
        Assert.Equal(100, s.Entitlement!.Plan.Monthly);
        s = await Act("refund", payment.Key, 10, "D");
        Assert.Equal(10, s.Invoices.Single().Due);
        Assert.Null(s.Entitlement);
        await using var gym = await Start();
        await gym.LoginAs(await gym.Owner(await NewGym()));
        Assert.Empty((await gym.Client.GetFromJsonAsync<Statement>(Gym + "/gym/subscription"))!.Invoices);
        Assert.False((await gym.Client.GetAsync(root + "/accounts")).IsSuccessStatusCode);
        await using var other = Create(await NewGym());
        await other.ExecuteAsync(async ct => Assert.Empty(await other.Database.SqlQueryRaw<int>("SELECT revision FROM public.saas_entries").ToArrayAsync(ct)));
    }
}
