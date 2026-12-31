using Gymvoryn.Billing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Gymvoryn.Infrastructure.Identity;

internal static class CommercialApi
{
    private sealed record Row(Guid Tenant, string Customer, string? Json);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static DateOnly Day(TimeProvider clock) => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
    private static async Task<Plan[]> Plans(IdentityWork w)
    {
        var rows = await w.Db.Database.SqlQueryRaw<string>("SELECT terms::text FROM public.saas_plans ORDER BY code,version DESC").ToArrayAsync(w.Ct);
        return rows.Select(x => JsonSerializer.Deserialize<Plan>(x, Json)!).ToArray();
    }
    internal static async Task<Statement[]> Read(IdentityWork w, Guid? id, DateOnly day)
    {
        var rows = await w.Db.Database.SqlQuery<Row>($"""
 SELECT t."Id" AS "Tenant",t."Details_Name" AS "Customer",e.event::text AS "Json"
 FROM public."Tenants" t LEFT JOIN public.saas_entries e ON e.tenant=t."Id"
 WHERE ({id}::uuid IS NULL OR t."Id"={id}) ORDER BY t."Details_Name",t."Id",e.revision
 """).ToArrayAsync(w.Ct);
        return rows.GroupBy(x => x.Tenant).Select(group => new Ledger(group.Key, group.First().Customer,
        group.Where(x => x.Json != null).Select(x => JsonSerializer.Deserialize<Entry>(x.Json!, Json)!).ToArray()).Read(day)).ToArray();
    }
    private static async Task<Statement> Post(IdentityWork w, Guid id, Command c, Guid actor, TimeProvider clock, bool automatic = false)
    {
        if (id == Guid.Empty) throw new InvalidInput();
        var db = w.Db.Database;
        await db.ExecuteSqlInterpolatedAsync($"SELECT set_config('gym.tenant_id',{id.ToString()},true),pg_advisory_xact_lock(hashtextextended({id.ToString()},71))", w.Ct);
        var state = (await Read(w, id, Day(clock))).SingleOrDefault() ?? throw new MissingGym();
        var previous = state.History.FirstOrDefault(x => x.Request.Key == c.Key);
        if (previous != null && previous.Request == c && previous.Actor == actor) return state;
        if (previous != null || state.Version != c.Expected) throw new DbUpdateConcurrencyException();
        if (c.Terms != null)
            await db.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({c.Terms.Code},72))", w.Ct);
        var plan = c.Terms == null ? null : (await Plans(w)).FirstOrDefault(x => x.Code == c.Terms.Code);
        var entry = new Ledger(id, state.Customer, state.History).Decide(c, actor, clock.GetUtcNow(), plan);
        var json = JsonSerializer.Serialize(entry, Json);
        var reference = c.Action is "record" or "refund" or "credit" or "reverse" ? c.Reference?.ToUpperInvariant() : null;
        var period = entry.Period;
        await db.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.saas_entries(tenant,revision,operation,event,period_start,reference,code,plan_version,invoice,payment)
 VALUES({id},{state.Version + 1},{c.Key},{json}::jsonb,{entry.Invoice?.Period.Start},{reference},{period?.Plan.Code},{period?.Plan.Version},{c.Invoice},{c.Payment})
 """, w.Ct);
        w.Actor = actor;
        w.Record(automatic ? "billing.automatic" : "billing." + c.Action, c.Key);
        return new Ledger(id, state.Customer, [.. state.History, entry]).Read(Day(clock));
    }
    // Serialize capacity reservations with plan changes. Existing sites remain usable.
    internal static async Task RequireCapacity(IdentityWork work, Guid tenant, bool installation, DateTimeOffset now,bool staff=false)
    {
        var sql = work.Db.Database;
        await sql.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({tenant.ToString()},71))", work.Ct);
        var state = (await Read(work, tenant, DateOnly.FromDateTime(now.UtcDateTime))).Single();
        var policy = LicenseApi.Policy(await LicenseApi.Load(work,tenant));
        if (state.Version == 0 && policy==null) return;
        var plan = state.Entitlement?.Plan ?? throw new AccessDenied();
        var feature=staff?"staff":installation?"installations":"branches";
        if(policy!=null&&(!policy.Valid()||!policy.Features.Contains(feature)||!plan.Features.Contains(feature)))throw new AccessDenied();
        if(staff){
            if(await work.Accounts.CountAsync(a=>a.Role!="GymOwner",work.Ct)>=plan.Staff)throw new AccessDenied();
            return;
        }
        var used = installation
            ? await sql.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value" FROM public."Installations" WHERE "TenantId"={tenant} AND "Status" IN (1,2,4)
                """).SingleAsync(work.Ct)
            : await sql.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value" FROM public."Branches" WHERE "TenantId"={tenant} AND "Status"<>3
                """).SingleAsync(work.Ct);
        if (used >= (installation ? Math.Min(plan.Installations,policy?.InstallationLimit??int.MaxValue) : plan.Branches)) throw new AccessDenied();
    }

    internal static void MapBilling(this WebApplication app)
    {
        var root = app.MapGroup("/api/v1/platform/billing").WithMetadata(new Realm(true)).RequireAuthorization("billing.view");
        root.MapGet("/plans", (IdentityStore store, RequestIdentity user, CancellationToken ct) => store.Run(Guid.Empty, user.OperationId, Plans, ct));
        root.MapPost("/plans", (Plan plan, IdentityStore store, RequestIdentity user, CancellationToken ct) => store.Run(Guid.Empty, user.OperationId, async w =>
        {
            plan.Validate();
            await w.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({plan.Code},72))", ct);
            if (((await Plans(w)).FirstOrDefault(x => x.Code == plan.Code)?.Version ?? 0) + 1 != plan.Version) throw new DbUpdateConcurrencyException();
            w.Actor = user.ActorId;
            await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.saas_plans(code,version,actor,terms) VALUES({plan.Code},{plan.Version},{w.Actor},{JsonSerializer.Serialize(plan, Json)}::jsonb)
 """, ct);
            w.Record("billing.plan");
            return plan;
        }, ct)).RequireAuthorization("billing.configure");
        root.MapGet("/accounts", (int? page, string? search, string? status, DateOnly? from, DateOnly? to, bool? invoices, IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
        store.Run(Guid.Empty, user.OperationId, async w =>
        {
            var index = page ?? 1;
            if (index is < 1 or > 100000 || search?.Length > 100 || from > to) throw new InvalidInput();
            var day = Day(clock);
            var rows = (await Read(w, null, day))
                .Where(x => invoices != true || x.Invoices.Any(b => (from == null || b.Invoice.Issued >= from) && (to == null || b.Invoice.Issued <= to)))
                .Where(x => (string.IsNullOrEmpty(search) || x.Customer.Contains(search, StringComparison.OrdinalIgnoreCase) ||
     x.Invoices.Any(i => i.Invoice.Number.Contains(search, StringComparison.OrdinalIgnoreCase))) &&
     (string.IsNullOrEmpty(status) || status == x.Status || status == "Upcoming" && x.Current?.End >= day && x.Current?.End <= day.AddDays(30))).ToArray();
            return new { total = rows.Length, items = rows.Skip((index - 1) * 10).Take(10) };
        }, ct));
        root.MapGet("/summary", (IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
        store.Run(Guid.Empty, user.OperationId, async w => Summary(await Read(w, null, Day(clock)), Day(clock)), ct));
        root.MapPost("/accounts/{id:guid}", (Guid id, Command input, IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
        {
            if (input.Action is "verify" or "reject" or "refund" or "reverse" or "credit" && !user.Principal!.Permissions.Contains("billing.approve")) throw new AccessDenied();
            return store.Run(Guid.Empty, user.OperationId, w => Post(w, id, input, user.ActorId!.Value, clock), ct);
        }).RequireAuthorization("billing.configure");
        app.MapGet("/api/v1/gym/subscription", (RequestIdentity user, IdentityStore store, TimeProvider clock, CancellationToken ct) =>
        {
            if (user.Principal is not { Role: "GymOwner", TenantId: Guid id }) throw new AccessDenied();
            return store.Run(id, user.OperationId, async w =>
            {
                var state = (await Read(w, id, Day(clock))).Single();
                return state with { History = state.History.Select(entry => entry with { Actor = Guid.Empty }).ToArray() };
            }, ct);
        }).WithMetadata(new Realm(false)).RequireAuthorization("settings.view");
    }

    internal static object Summary(Statement[] states, DateOnly today)
    {
        var active = states.Where(s => s.Status == "Active").Select(x => x.Current!).ToArray();
        var invoices = states.SelectMany(x => x.Invoices).ToArray();
        return new
        {
            gyms = states.Length,
            active = active.Length,
            trials = states.Count(x => x.Status == "Trial"),
            monthly = active.Count(x => !x.Terms.Annual),
            yearly = active.Count(x => x.Terms.Annual),
            cancelled = states.Count(x => x.Status == "Cancelled"),
            expiring = active.Count(x => x.End <= today.AddDays(30)),
            overdue = invoices.Count(x => x.Status == "Overdue"),
            planDistribution = states.Where(x=>x.Current is not null)
                .GroupBy(x=>(x.Current!.Plan.Code,x.Current.Plan.Version,x.Current.Plan.Name))
                .Select(g=>new {code=g.Key.Code,version=g.Key.Version,name=g.Key.Name,total=g.Count(),active=g.Count(x=>x.Status=="Active"),trial=g.Count(x=>x.Status=="Trial")})
                .OrderBy(x=>x.code,StringComparer.Ordinal).ThenBy(x=>x.version).ToArray(),
            currencies = active.Select(x=>x.Plan.Currency).Concat(invoices.Select(x=>x.Invoice.Period.Plan.Currency))
                .Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal).Select(currency =>
            {
                var annual = active.Where(x => x.Plan.Currency == currency).Sum(x =>
                {
                    var line = Ledger.Price(x); return (line.Price - line.Discount) * (x.Terms.Annual ? 1 : 12);
                });
                var matching=invoices.Where(x=>x.Invoice.Period.Plan.Currency==currency).ToArray();
                return new { currency, mrr = Math.Round(annual / 12, 2), arr = annual,
                    collected = matching.Sum(x => x.Paid), outstanding = matching.Sum(x => x.Due) };
            }).ToArray()
        };
    }
    internal static async Task Renew(IdentityStore store, TimeProvider clock, CancellationToken ct)
    {
        var day = Day(clock);
        var states = await store.Run(Guid.Empty, Guid.NewGuid(), w => Read(w, null, day), ct);
        foreach (var state in states)
        {
            if (state.Current is not { Terms.Auto: true } a || state.Next != null || state.Status is "Suspended" or "Cancelled" ||
            a.End.AddDays(-a.Terms.Lead) > day || !a.Trial && state.Invoices.Last().Due != 0) continue;
            var actor = state.History.Last(x => x.Period != null).Actor;
            try
            {
                await store.Run(Guid.Empty, Guid.NewGuid(), w => Post(w, state.Tenant, new("renew", Guid.NewGuid(), state.Version), actor, clock, true), ct);
            }
            catch (DbUpdateConcurrencyException) { /* Concurrent scheduler committed first. */ }
        }
    }
}

public sealed class BillingScheduler(IServiceScopeFactory services, ILogger<BillingScheduler> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = services.CreateScope();
                await CommercialApi.Renew(scope.ServiceProvider.GetRequiredService<IdentityStore>(), TimeProvider.System, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception) { log.LogWarning("Commercial renewal scan incomplete. Retrying next interval."); }
            await Task.Delay(TimeSpan.FromHours(1), ct);
        }
    }
}
