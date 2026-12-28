using Smartclean.Domain.Enums;

namespace Smartclean.Application.Services.CleanCheck;

// ISO weekday 1 (Monday) to 7 (Sunday). All dates and deadline times are German local calendar values.
public static class CleaningSchedule
{
    public static int IsoDay(DateOnly date) => ((int)date.DayOfWeek + 6) % 7 + 1;
    public static bool IsWorkday(int mask, DateOnly date) => (mask & (1 << (IsoDay(date) - 1))) != 0;
    public static int Mask(IEnumerable<int> days) => days.Aggregate(0, (mask, day) => mask | (1 << (day - 1)));
    public static int[] Days(int mask) => Enumerable.Range(1, 7).Where(d => (mask & (1 << (d - 1))) != 0).ToArray();

    public static bool IsDue(int mask, CleaningFrequency frequency, int? day, DateOnly date)
    {
        if (!IsWorkday(mask, date)) return false;
        if (frequency == CleaningFrequency.Daily) return true;
        if (frequency == CleaningFrequency.Weekly) return day == IsoDay(date);
        if (frequency != CleaningFrequency.Monthly || day is not (>= 1 and <= 28)) return false;
        // First configured workday on or after the monthly date. If none remains,
        // use the last configured workday in that month (never silently omit a month).
        var target = new DateOnly(date.Year, date.Month, day.GetValueOrDefault());
        var last = new DateOnly(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
        while (target < last && !IsWorkday(mask, target)) target = target.AddDays(1);
        while (!IsWorkday(mask, target)) target = target.AddDays(-1);
        return target == date;
    }
}
