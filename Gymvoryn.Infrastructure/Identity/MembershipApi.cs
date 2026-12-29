using Gymvoryn.Domain.Members;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record TermCommand(Guid Operation, Guid Branch, string Action, int Expected, Guid? Member = null,
 MembershipPlanVersion? Plan = null, Guid? Package = null, DateOnly? Start = null, decimal Discount = 0,
 Guid? Period = null, DateOnly? Until = null, string? Reason = null);
internal sealed record TermEvent(Guid Tenant, Guid Branch, Guid Operation, string Stream, int Version, Guid Actor, DateTimeOffset At,
 string Action, string Digest, Guid? Member, MembershipPlanVersion? Plan, Guid? Package, MembershipPeriod? Term, string? Reason);
internal sealed record TermRow(long Revision, string Data)
{
    public TermEvent Decode() => JsonSerializer.Deserialize<TermEvent>(Data, MemberApi.Json) ?? throw new InvalidInput();
}
internal static partial class MemberApi
{
    internal static async Task<DateTime> LocalTime(IdentityWork w, DateTimeOffset now)
    {
        var zone = await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_TimeZoneId" AS "Value" FROM public."Tenants" """).SingleAsync(w.Ct);
        return TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime;
    }
    internal static IQueryable<TermRow> Events(IdentityWork w, Guid branch, long after = 0) => w.Db.Database.SqlQuery<TermRow>($"""
 SELECT revision AS "Revision",data::text AS "Data" FROM public.membership_events WHERE branch={branch} AND revision>{after}
 """).OrderBy(x => x.Revision);
    internal static async Task Append(IdentityWork w, TermEvent e, long? revision = null)
    {
        var starts = e.Term?.Start;
        var ends = e.Term?.End;
        var serialized = JsonSerializer.Serialize(e, Json);
        if (revision == null) await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.membership_events(tenant,branch,operation,stream,version,member,plan_id,starts,ends,data)
 VALUES({w.Scope},{e.Branch},{e.Operation},{e.Stream},{e.Version},{e.Member},{e.Package},{starts},{ends},{serialized}::jsonb)
 """, w.Ct);
        else await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.membership_events(tenant,branch,operation,stream,version,member,plan_id,starts,ends,data,revision)
 VALUES({w.Scope},{e.Branch},{e.Operation},{e.Stream},{e.Version},{e.Member},{e.Package},{starts},{ends},{serialized}::jsonb,{revision})
 """, w.Ct);
    }
    internal static async Task<TermEvent> ExecuteTerm(IdentityWork w, TermCommand c, DateTimeOffset now, bool approve)
    {
        if (c.Operation == Guid.Empty || w.Actor == null || c.Reason?.Length > 200) throw new InvalidInput();
        await w.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({w.Scope.ToString()},812))", w.Ct);
        var day = DateOnly.FromDateTime(await LocalTime(w, now));
        var all = (await Events(w, c.Branch).ToArrayAsync(w.Ct)).Select(x => x.Decode()).ToArray();
        var prior = all.SingleOrDefault(x => x.Operation == c.Operation);
        if (prior != null) return prior.Actor == w.Actor && prior.Digest == Hash(c) ? prior : throw new DbUpdateConcurrencyException();
        var stream = c.Member?.ToString() ?? "package/" + c.Plan?.Code;
        var history = all.Where(x => x.Stream == stream).ToArray();
        if (history.Length != c.Expected) throw new DbUpdateConcurrencyException();
        MembershipPeriod? term = null;
        Guid? package = null;
        if (c.Action == "package" && c.Member == null && c.Plan is { } plan && plan.Branch == c.Branch && plan.Version == history.Length + 1)
        {
            plan.Validate();
        }
        else
        {
            if (c.Member is not { } id || c.Plan != null || c.Discount != 0 && !approve) throw new AccessDenied();
            var member = await Get(w, id, [c.Branch]);
            var latest = history.GroupBy(x => x.Term!.Id).Select(g => g.Last()).ToArray();
            if (c.Action is "assign" or "renew")
            {
                if (member.Status != MemberStatus.Active || c.Start is not { } start || start < member.Registered || c.Action == "assign" != (history.Length == 0)) throw new InvalidInput();
                var selected = all.SingleOrDefault(x => x.Operation == c.Package && x.Plan != null) ?? throw new InvalidInput();
                if (all.Last(x => x.Stream == selected.Stream) != selected) throw new DbUpdateConcurrencyException();
                package = selected.Operation;
                var last = latest.LastOrDefault(x => !x.Term!.Cancelled)?.Term;
                term = MembershipPeriod.Assign(c.Operation, selected.Plan!, day, start, c.Discount, last);
            }
            else
            {
                var target = latest.SingleOrDefault(x => x.Term!.Id == c.Period) ?? throw new InvalidInput();
                package = target.Package;
                term = target.Term!.Change(c.Action, day, c.Until, c.Reason!);
                if (!term.Cancelled && latest.Any(x => x.Term!.Id != term.Id && !x.Term.Cancelled && x.Term.Start < term.End && term.Start < x.Term.End)) throw new DbUpdateConcurrencyException();
            }
        }
        var e = new TermEvent(w.Scope, c.Branch, c.Operation, stream, c.Expected + 1, w.Actor.Value, now, c.Action, Hash(c), c.Member, c.Plan, package, term, c.Reason);
        await Append(w, e);
        if (c.Action is "assign" or "renew") await BillTerm(w, e, day);
        w.Record("membership." + c.Action, c.Operation);
        return e;
    }
    private static void MapMemberships(WebApplication app)
    {
        MapFinance(app);
        var root = app.MapGroup("/api/v1/gym/memberships").WithMetadata(new Realm(false)).RequireAuthorization("memberships.view");
        root.MapPost("", (TermCommand command, IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
        Run(store, user, clock, true, (w, p, allowed) =>
        {
            bool approve = p.Permissions.Contains("memberships.approve");
            if (!allowed.Contains(command.Branch) || !p.Permissions.Contains(command.Action == "assign" ? "memberships.create" : "memberships.update") ||
     command.Action == "package" && p.Role != "GymOwner" || command.Action is "cancel" or "suspend" && !approve) throw new AccessDenied();
            return ExecuteTerm(w, command, clock.GetUtcNow(), approve);
        }, ct, "memberships"));
        root.MapGet("", (Guid branch, Guid? member, int? page, bool? export, IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
        Run(store, user, clock, false, async (w, p, allowed) =>
        {
            if (!allowed.Contains(branch) || export == true && !p.Permissions.Contains("memberships.export")) throw new AccessDenied();
            var index = page ?? 1;
            if (index is < 1 or > 100000) throw new InvalidInput();
            var local = await LocalTime(w, clock.GetUtcNow());
            var today = DateOnly.FromDateTime(local);
            var all = (await Events(w, branch).ToArrayAsync(ct)).Select(x => x.Decode()).ToArray();
            var plans = all.Where(x => x.Plan != null).Reverse().ToArray();
            var history = all.Where(x => x.Member != null && (member == null || member == x.Member)).Reverse().ToArray();
            var account = member.HasValue ? await Get(w, member.Value, [branch]) : null;
            var settled = account == null ? new Dictionary<Guid, InvoiceBalance>() : await Settled(w, branch, account.Id, today);
            var periods = history.DistinctBy(x => x.Term!.Id).Select(x =>
            {
                var t = x.Term!;
                var days = t.End.DayNumber - today.DayNumber;
                return new
                {
                    x.Member,
                    x.Version,
                    term = t,
                    status = t.Status(today),
                    days,
                    remind = days > 0 && days <= t.Plan.ReminderDays && !t.Cancelled,
                    eligibility = account == null ? null : MembershipEligibility.Check(account, branch, t, local, settled.TryGetValue(t.Id, out var balance) && (t.Plan.Settlement ?? new SettlementPolicy(0, 0, 0, 0)).Satisfied(balance, today))
                };
            }).ToArray();
            if (export == true) w.Record("membership.export");
            var valid = periods.Where(x => !x.term.Cancelled && x.days > 0).ToArray();
            return new
            {
                today,
                plans,
                hasAgreement = periods.Any(x => !x.term.Cancelled),
                version = history.Length,
                history = history.Skip((index - 1) * 20).Take(20),
                periods = periods.Skip((index - 1) * 20).Take(20),
                total = periods.Length,
                counts = periods.GroupBy(x => x.status).ToDictionary(g => g.Key, g => g.Count()),
                packages = valid.GroupBy(x => x.term.Plan.Code).ToDictionary(g => g.Key, g => g.Count()),
                renewals = history.Count(x => x.Action == "renew" && x.At >= clock.GetUtcNow().AddDays(-30)),
                lastDay = valid.Count(x => x.days == 1),
                week = valid.Count(x => x.days <= 7),
                month = valid.Count(x => x.days <= 30)
            };
        }, ct, "memberships"));
    }
}
