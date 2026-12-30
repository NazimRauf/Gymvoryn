namespace Gymvoryn.Devices.Core;

public sealed record CountedVisit(Guid Operation, DateOnly Day, DateTimeOffset At);
public sealed record VisitLimits(int? Daily=null, int? Weekly=null, int? Monthly=null,
    int ReentryMinutes=0, int MinimumMinutes=0)
{
    public bool Valid => Daily is not <=0 && Weekly is not <=0 && Monthly is not <=0 &&
        ReentryMinutes is >=0 and <=1440 && MinimumMinutes is >=0 and <=10080;

    public string Check(IEnumerable<CountedVisit> history, CountedVisit proposed)
    {
        if(!Valid || proposed.Operation==Guid.Empty) throw new InvalidDataException();
        var visits=history.DistinctBy(v=>v.Operation).ToArray();
        if(visits.Any(v=>v.Operation==proposed.Operation)) return "duplicate";
        var day=proposed.Day;
        var monday=day.AddDays(-((int)day.DayOfWeek+6)%7);
        if(visits.Length>0)
        {
            var last=visits.MaxBy(v=>v.At)!;
            var elapsed=(proposed.At-last.At).TotalMinutes;
            if(elapsed<0) return "clock_rollback";
            if(ReentryMinutes>0 && elapsed<ReentryMinutes && last.Day==day) return "reentry";
            if(elapsed<MinimumMinutes) return "visit_interval";
        }
        if(visits.Count(v=>v.Day==day)>=Daily) return "daily_limit";
        if(visits.Count(v=>v.Day>=monday && v.Day<monday.AddDays(7))>=Weekly) return "weekly_limit";
        if(visits.Count(v=>v.Day.Year==day.Year && v.Day.Month==day.Month)>=Monthly) return "monthly_limit";
        return "eligible";
    }
}
