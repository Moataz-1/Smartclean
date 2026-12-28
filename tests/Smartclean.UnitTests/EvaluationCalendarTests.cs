using Microsoft.Extensions.Configuration;
using Smartclean.API.Helper;
using Smartclean.Application.Services.CleanCheck;
using Smartclean.Domain.Enums;

namespace Smartclean.UnitTests;

public sealed class EvaluationCalendarTests
{
    [Fact]
    public void Weekly_YearBoundary_OpensMonday_AndExpiresSunday()
    {
        var week = Assert.IsType<EvaluationPeriod>(EvaluationCalendar.Resolve(EvaluationKind.Weekly, null, new(2027, 1, 4)));
        Assert.Equal(new DateOnly(2026, 12, 28), week.Start);
        Assert.Equal(new DateOnly(2027, 1, 3), week.End);
        Assert.Equal(new DateOnly(2027, 1, 10), week.DueOn);
        Assert.False(week.Required);
        Assert.True(week.CanSubmit(new(2027, 1, 10)));
        Assert.False(week.CanSubmit(new(2027, 1, 11)));
    }

    [Fact]
    public void Monthly_LeapYear_Required_AndLateSubmissionAllowed()
    {
        var month = Assert.IsType<EvaluationPeriod>(EvaluationCalendar.Resolve(EvaluationKind.Monthly, null, new(2028, 3, 1)));
        Assert.Equal(new DateOnly(2028, 2, 1), month.Start);
        Assert.Equal(new DateOnly(2028, 2, 29), month.End);
        Assert.Equal(new DateOnly(2028, 3, 31), month.DueOn);
        Assert.True(month.Required);
        Assert.True(month.IsOverdue(new(2028, 4, 1)));
        Assert.True(month.CanSubmit(new(2028, 4, 1)));
    }

    [Fact]
    public void Invalid_Current_Future_AndNonCanonicalPeriodsRejected()
    {
        var today = new DateOnly(2027, 1, 4);
        Assert.Null(EvaluationCalendar.Resolve(EvaluationKind.Weekly, today, today));
        Assert.Null(EvaluationCalendar.Resolve(EvaluationKind.Monthly, new(2027, 1, 1), today));
        Assert.Null(EvaluationCalendar.Resolve(EvaluationKind.Weekly, new(2026, 12, 30), today));
        Assert.Null(EvaluationCalendar.Resolve(EvaluationKind.Monthly, new(2026, 12, 2), today));
        Assert.Null(EvaluationCalendar.Resolve((EvaluationKind)99, null, today));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public void GermanCalendar_UsesLocalMidnight_AndDst()
    {
        Assert.Equal(new DateOnly(2027, 7, 1), EvaluationCalendar.Today(new FixedClock(new(2027, 6, 30, 22, 30, 0, TimeSpan.Zero))));
        Assert.Equal(new DateOnly(2027, 6, 30), EvaluationCalendar.Today(new FixedClock(new(2027, 6, 30, 21, 59, 0, TimeSpan.Zero))));
    }

    [Fact]
    public void Qr_OnlyConfiguredFrontendUrl_DeterministicPng()
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AppSettings:FrontendBaseUrl"] = "https://example.invalid/"
        }).Build();
        var qr = new PublicReviewQr(cfg);
        Assert.Equal("https://example.invalid/bewertungen", qr.TargetUrl);
        Assert.NotNull(qr.Image);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, qr.Image[..8]);
        Assert.Equal(qr.Image, new PublicReviewQr(cfg).Image);
        foreach (var url in new[] { "http://example.invalid", "https://a:b@example.invalid", "https://example.invalid/?token=x", "https://example.invalid/#x" })
        {
            cfg["AppSettings:FrontendBaseUrl"] = url;
            Assert.Null(new PublicReviewQr(cfg).Image);
        }
    }
}
