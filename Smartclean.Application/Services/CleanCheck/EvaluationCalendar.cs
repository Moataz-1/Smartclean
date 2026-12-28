using Smartclean.Domain.Enums;

namespace Smartclean.Application.Services.CleanCheck;

public sealed record EvaluationPeriod(DateOnly Start, DateOnly End, DateOnly OpensOn, DateOnly DueOn, bool Required)
{
    public bool IsOverdue(DateOnly today) => today > DueOn;
    public bool CanSubmit(DateOnly today) => today >= OpensOn && (Required || today <= DueOn);
}

public static class EvaluationCalendar
{
    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).DateTime);

    public static EvaluationPeriod? Resolve(EvaluationKind kind, DateOnly? start, DateOnly today)
    {
        if (today.Year < 2 || today.Year >= 9999 || kind is not (EvaluationKind.Weekly or EvaluationKind.Monthly))
            return null;
        var monthly = kind == EvaluationKind.Monthly;
        var current = monthly ? new DateOnly(today.Year, today.Month, 1)
            : today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var s = start ?? (monthly ? current.AddMonths(-1) : current.AddDays(-7));
        if (s.Year < 2 || s >= current || (monthly ? s.Day != 1 : s.DayOfWeek != DayOfWeek.Monday)) return null;
        var opens = monthly ? s.AddMonths(1) : s.AddDays(7);
        var due = monthly ? opens.AddMonths(1).AddDays(-1) : opens.AddDays(6);
        return new(s, opens.AddDays(-1), opens, due, monthly);
    }
}
