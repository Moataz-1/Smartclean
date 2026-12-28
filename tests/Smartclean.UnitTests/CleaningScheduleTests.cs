using Smartclean.Application.Services.CleanCheck;
using Smartclean.Domain.Enums;

namespace Smartclean.UnitTests;

public sealed class CleaningScheduleTests
{
    [Fact]
    public void Daily_UsesOnlyConfiguredWorkdays()
    {
        var mask = CleaningSchedule.Mask([1, 3, 5]);
        Assert.Equal(new[] { 1, 3, 5 }, CleaningSchedule.Days(mask));
        Assert.True(CleaningSchedule.IsDue(mask, CleaningFrequency.Daily, null, new(2027, 1, 4)));
        Assert.False(CleaningSchedule.IsDue(mask, CleaningFrequency.Daily, null, new(2027, 1, 5)));
    }

    [Fact]
    public void Weekly_UsesIsoWeekday()
    {
        var mask = CleaningSchedule.Mask([1, 5, 7]);
        Assert.True(CleaningSchedule.IsDue(mask, CleaningFrequency.Weekly, 7, new(2027, 1, 10)));
        Assert.False(CleaningSchedule.IsDue(mask, CleaningFrequency.Weekly, 7, new(2027, 1, 8)));
    }

    [Fact]
    public void Monthly_AdvancesToNextWorkday()
    {
        var mask = CleaningSchedule.Mask([1]);
        Assert.True(CleaningSchedule.IsDue(mask, CleaningFrequency.Monthly, 1, new(2027, 1, 4)));
        Assert.False(CleaningSchedule.IsDue(mask, CleaningFrequency.Monthly, 1, new(2027, 1, 11)));
    }

    [Fact]
    public void Monthly_FallsBackToLastWorkdayWhenNoLaterDay()
    {
        var mask = CleaningSchedule.Mask([1]);
        Assert.True(CleaningSchedule.IsDue(mask, CleaningFrequency.Monthly, 28, new(2027, 2, 22)));
        Assert.False(CleaningSchedule.IsDue(mask, CleaningFrequency.Monthly, 28, new(2027, 3, 1)));
    }
}
