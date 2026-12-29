using Gymvoryn.Domain.Common;

namespace Gymvoryn.Domain.Members;

public sealed record SettlementPolicy(decimal MinimumPaid, decimal CreditAllowance, int GraceDays, int DueDays)
{
    public bool Satisfied(InvoiceBalance balance, DateOnly today)
    {
        if (balance.Document.Period == null || balance.Credited != 0) return false;
        return balance.Outstanding == 0 || balance.Outstanding <= CreditAllowance ||
        MinimumPaid > 0 && balance.Paid >= MinimumPaid ||
        GraceDays > 0 && balance.Document.Start is { } start && today >= start && today < start.AddDays(GraceDays);
    }
}
public sealed record MembershipPlanVersion(Guid Branch, string Code, int Version, string Name, string Terms,
 string Unit, int Duration, decimal Price, decimal Joining, string Currency, bool Active, bool Future, bool Renewable,
 int FreezeDays, bool Extend, int Opens, int Closes, int ReminderDays, int? Visits = null, bool RequireSettlement = false,
 [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SettlementPolicy? Settlement = null)
{
    public void Validate()
    {
        if (Settlement is { } s && (!Money(s.MinimumPaid) || !Money(s.CreditAllowance) || s.GraceDays is < 0 or > 365 || s.DueDays is < 0 or > 365 ||
         !RequireSettlement && (s.MinimumPaid > 0 || s.CreditAllowance > 0 || s.GraceDays > 0))) throw new BusinessRuleException("package.settlement");
        MemberProfile.Field(Name, 100, true);
        MemberProfile.Field(Terms, 500, true);
        if (Branch == Guid.Empty || Version < 1 || Code is not { Length: > 0 and <= 24 } || Code.Any(c => !char.IsAsciiLetterUpper(c) && !char.IsAsciiDigit(c) && c != '-') ||
        Currency is not { Length: 3 } || !Currency.All(char.IsAsciiLetterUpper) || Duration < 1 || Duration > (Unit switch { "day" => 3660, "week" => 520, "month" => 120, "year" => 10, _ => 0 }) ||
        !Money(Price) || !Money(Joining) || FreezeDays is < 0 or > 365 || Opens < 0 || Closes > 1440 || Opens >= Closes || ReminderDays is < 0 or > 365 || Visits is <= 0)
            throw new BusinessRuleException("package.invalid");
    }
    internal static bool Money(decimal amount) => amount is >= 0 and <= 999999999m && decimal.Round(amount, 2) == amount;
    public DateOnly End(DateOnly start) => Unit switch
    {
        "day" => start.AddDays(Duration),
        "week" => start.AddDays(7 * Duration),
        "month" => start.AddMonths(Duration),
        "year" => start.AddYears(Duration),
        _ => throw new BusinessRuleException("package.duration")
    };
}

public sealed record MembershipFreeze(DateOnly Start, DateOnly Until, string Reason);
public sealed record MembershipPeriod(Guid Id, MembershipPlanVersion Plan, DateOnly Start, DateOnly End,
 decimal Joining, decimal Discount, MembershipFreeze[] Freezes, bool Suspended = false, bool Cancelled = false)
{
    public string Status(DateOnly day) => Cancelled ? "Cancelled" : day >= End ? "Expired" : Suspended ? "Suspended" : day < Start ? "Scheduled" :
    Freezes.Any(f => day >= f.Start && day < f.Until) ? "Frozen" : "Active";
    public static MembershipPeriod Assign(Guid operation, MembershipPlanVersion plan, DateOnly day, DateOnly start, decimal discount, MembershipPeriod? previous)
    {
        plan.Validate();
        var renewal = previous is { Cancelled: false };
        var fee = renewal ? 0 : plan.Joining;
        if (operation == Guid.Empty || !plan.Active || start < day || start > day.AddYears(5) || start > day && !plan.Future ||
        !MembershipPlanVersion.Money(discount) || discount > fee + plan.Price ||
        renewal && (!previous!.Plan.Renewable || previous.Suspended || previous.Plan.Branch != plan.Branch || start < previous.End))
            throw new BusinessRuleException("membership.assignment");
        return new(operation, plan, start, plan.End(start), fee, discount, []);
    }
    public MembershipPeriod Change(string action, DateOnly day, DateOnly? until, string reason)
    {
        MemberProfile.Field(reason, 200, true);
        var status = Status(day);
        if (action == "cancel" && status is not ("Expired" or "Cancelled")) return this with { Cancelled = true };
        if (action == "suspend" && status == "Active") return this with { Suspended = true };
        if (action == "resume" && status == "Suspended") return this with { Suspended = false };
        if (action == "resume" && status == "Frozen" && day > Freezes[^1].Start)
            return this with
            {
                End = Plan.Extend ? End.AddDays(day.DayNumber - Freezes[^1].Until.DayNumber) : End,
                Freezes = [.. Freezes[..^1], Freezes[^1] with { Until = day }]
            };
        if (action == "freeze" && status == "Active" && until is { } stop && stop > day && (Plan.Extend || stop <= End))
        {
            var length = stop.DayNumber - day.DayNumber;
            if (Freezes.Sum(f => f.Until.DayNumber - f.Start.DayNumber) + length <= Plan.FreezeDays)
                return this with { Freezes = [.. Freezes, new(day, stop, reason)], End = Plan.Extend ? End.AddDays(length) : End };
        }
        throw new BusinessRuleException("membership.transition");
    }
}
public sealed record MembershipEligibility(bool Allowed, string Reason)
{
    public static MembershipEligibility Check(Member member, Guid branch, MembershipPeriod period, DateTime local, bool settled = false)
    {
        var p = period.Plan;
        var minutes = local.Hour * 60 + local.Minute;
        var reason = member.Status != MemberStatus.Active ? "account" : branch != member.Branch || branch != p.Branch ? "branch" :
        period.Status(DateOnly.FromDateTime(local)) != "Active" ? "period" : minutes < p.Opens || minutes >= p.Closes ? "schedule" :
        p.Visits != null ? "visits_unverified" : p.RequireSettlement && !settled ? "settlement_unverified" : "eligible";
        return new(reason == "eligible", reason);
    }
}
public sealed record MembershipObligation(Guid Tenant, Guid Member, Guid Period, decimal Amount, string Currency);
public interface IMembershipReminder { Task Notify(Guid tenant, Guid member, Guid period, DateOnly end, CancellationToken ct); }
