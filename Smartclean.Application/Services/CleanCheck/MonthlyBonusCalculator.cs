namespace Smartclean.Application.Services.CleanCheck;

public sealed record BonusDay(DateOnly Date, int Tasks, int Checked, bool Completed, bool HasDeadline, bool OnTime, int[] SignedParticipants);
public sealed record CalculatedBonus(long MaximumCents, int QualityBasisPoints, int ScheduledDays, int CompletedDays, IReadOnlyDictionary<int,long> Shares)
{
    public long AwardedCents => Shares.Values.Sum();
}

public static class MonthlyBonusCalculator
{
    // All amounts are whole cents, rounded down to prevent exceeding the cap.
    // The contractual daily share is earned only after completion and all signatures.
    public static CalculatedBonus Calculate(decimal profitBeforeTaxesAndBonus, int stars, int complaints, IReadOnlyList<BonusDay> days)
    {
        if (stars is < 1 or > 5 || complaints < 0 || days.Count is < 1 or > 31 ||
            days.Select(x => x.Date).Distinct().Count() != days.Count ||
            days.Any(x => x.Tasks < 1 || x.Checked < 0 || x.Checked > x.Tasks ||
                (x.Completed && (x.Checked != x.Tasks || x.SignedParticipants.Length == 0)) ||
                x.SignedParticipants.Distinct().Count() != x.SignedParticipants.Length))
            throw new ArgumentException("Ungültige Prämiengrundlage");
        var count = days.Count;
        var completed = days.Count(x => x.Completed);
        var deadlines = days.Count(x => x.HasDeadline);
        var fixedFraction = (decimal)deadlines / count;
        var checklist = (decimal)days.Sum(x => x.Checked) / days.Sum(x => x.Tasks);
        var adherence = (decimal)completed / count;
        var complaintScore = 1m - Math.Min(1m, (decimal)complaints / count);
        var punctuality = deadlines == 0 ? 0m : (decimal)days.Count(x => x.HasDeadline && x.Completed && x.OnTime) / deadlines;
        var quality = stars / 5m * 0.50m +
            checklist * (0.25m - 0.05m * fixedFraction) +
            adherence * (0.15m - 0.05m * fixedFraction) +
            complaintScore * (0.10m - 0.05m * fixedFraction) +
            punctuality * 0.15m * fixedFraction;
        var maximum = checked((long)decimal.Floor(Math.Max(0m, profitBeforeTaxesAndBonus) * 20m));
        var bps = (int)decimal.Floor(quality * 10000m);
        var earnedDaily = (long)decimal.Floor(maximum * (decimal)bps / 10000m / count);
        var shares = new Dictionary<int,long>();
        foreach (var day in days.Where(x => x.Completed).OrderBy(x => x.Date))
        {
            var participants = day.SignedParticipants.Order().ToArray();
            long amount = earnedDaily / participants.Length;
            long remainder = earnedDaily % participants.Length;
            for (int i = 0; i < participants.Length; i++)
                shares.Add(participants[i], amount + (i < remainder ? 1 : 0));
        }
        return new(maximum, bps, count, completed, shares);
    }
}
