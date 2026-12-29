using Smartclean.Application.Services.CleanCheck;

namespace Smartclean.UnitTests;

public sealed class MonthlyBonusTests
{
    private static BonusDay Day(int day,bool completed=true,bool deadline=false,bool onTime=true,params int[] people) =>
        new(new(2027,1,day),2,completed?2:0,completed,deadline,onTime,people);

    [Fact]
    public void FullProfit_TwoWorkersAndSubstitute_ExactShares()
    {
        var result=MonthlyBonusCalculator.Calculate(500,5,0,[Day(4,true,false,true,1,2),Day(5,true,false,true,3)]);
        Assert.Equal(10000,result.MaximumCents);
        Assert.Equal(10000,result.QualityBasisPoints);
        Assert.Equal(2500,result.Shares[1]);
        Assert.Equal(2500,result.Shares[2]);
        Assert.Equal(5000,result.Shares[3]);
    }
    [Fact]
    public void PunctualityOnlyWhenDeadlineAgreed()
    {
        Assert.Equal(10000,MonthlyBonusCalculator.Calculate(500,5,0,[Day(4,true,false,false,1)]).QualityBasisPoints);
        Assert.Equal(8500,MonthlyBonusCalculator.Calculate(500,5,0,[Day(4,true,true,false,1)]).QualityBasisPoints);
        Assert.Equal(9250,MonthlyBonusCalculator.Calculate(500,5,0,[Day(4,true,false,false,1),Day(5,true,true,false,2)]).QualityBasisPoints);
    }
    [Fact]
    public void MissingDayAndComplaint_ReduceAward_AndNoShareForAbsentWorker()
    {
        var result=MonthlyBonusCalculator.Calculate(500,5,1,[Day(4,true,false,true,1),Day(5,false,false,false)]);
        Assert.Equal(7500,result.QualityBasisPoints);
        Assert.Equal(3750,result.AwardedCents);
        Assert.Single(result.Shares);
    }
    [Fact]
    public void ZeroProfit_AndOddCentRemainder()
    {
        Assert.Equal(0,MonthlyBonusCalculator.Calculate(-50,5,0,[Day(4,true,false,true,1)]).AwardedCents);
        var result=MonthlyBonusCalculator.Calculate(0.15m,5,0,[Day(4,true,false,true,2,1)]);
        Assert.Equal(3,result.MaximumCents);
        Assert.Equal(2,result.Shares[1]);
        Assert.Equal(1,result.Shares[2]);
    }
    [Fact]
    public void RejectsInvalidInputAndDuplicateDates()
    {
        Assert.Throws<ArgumentException>(()=>MonthlyBonusCalculator.Calculate(500,6,0,[Day(4,true,false,true,1)]));
        Assert.Throws<ArgumentException>(()=>MonthlyBonusCalculator.Calculate(500,5,0,[Day(4,true,false,true,1),Day(4,true,false,true,2)]));
    }
}
