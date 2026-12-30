namespace Gymvoryn.Devices.Core;

public sealed record TimeSlot(Guid Id, string Name, string Description, int Start, int End, int[] Days,
    DateOnly From, DateOnly? Until, bool Active, bool FullDay, DateOnly[] Holidays, int Grace=0)
{
    public bool Valid => Id!=Guid.Empty && !string.IsNullOrWhiteSpace(Name) && Name.Length<=80 &&
        Description is {Length:<=160} && !Name.Any(char.IsControl) && !Description.Any(char.IsControl) &&
        Days is {Length:>0 and <=7} && Days.All(d=>d is >=0 and <=6) && Days.Distinct().Count()==Days.Length &&
        From.Year is >=2000 and <=2100 && (Until==null || Until>=From && Until.Value.Year<=2100) &&
        Holidays is {Length:<=366} && Grace is >=0 and <=120 &&
        (FullDay ? Start==0 && End==1440 && Grace==0 :
            Start is >=0 and <1440 && End is >=0 and <1440 && Start!=End);

    public bool Open(DateTime local)
    {
        var today=DateOnly.FromDateTime(local);
        if(!Active || today<From || today>Until || Holidays.Contains(today)) return false;
        // Grace extends closing only. An overnight interval belongs to its opening weekday.
        for(int offset=0;offset<=2;offset++)
        {
            var origin=today.AddDays(-offset);
            if(origin<From || !Days.Contains((int)origin.DayOfWeek) || Holidays.Contains(origin)) continue;
            int minute=offset*1440+local.Hour*60+local.Minute;
            if(minute>=Start && minute<(End>Start?End:End+1440)+Grace) return true;
        }
        return false;
    }
}
