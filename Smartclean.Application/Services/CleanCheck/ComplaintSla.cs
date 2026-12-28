namespace Smartclean.Application.Services.CleanCheck;

// German local office hours. A six-hour response obligation counts working
// time only; holidays are not yet modeled. Persist the computed UTC deadline.
public sealed class ComplaintSla
{
    private static readonly TimeZoneInfo GermanTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    public DateTime DueAt(DateTime utc)
    {
        if (utc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required", nameof(utc));
        var cursor = TimeZoneInfo.ConvertTimeFromUtc(utc, GermanTime);
        var remaining = TimeSpan.FromHours(6);
        while (true)
        {
            var start = cursor.Date.AddHours(8);
            var end = cursor.Date.AddHours(18);
            if (cursor.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || cursor >= end)
            {
                cursor = cursor.Date.AddDays(1).AddHours(8);
                continue;
            }
            if (cursor < start) cursor = start;
            var available = end - cursor;
            if (remaining <= available)
                return TimeZoneInfo.ConvertTimeToUtc(cursor + remaining, GermanTime);
            remaining -= available;
            cursor = cursor.Date.AddDays(1).AddHours(8);
        }
    }

    public static bool Late(DateTime due, DateTime? firstResponse, DateTime now) =>
        (firstResponse ?? now) > due;
}
