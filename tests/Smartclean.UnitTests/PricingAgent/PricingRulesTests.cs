using Microsoft.AspNetCore.Authorization;
using Smartclean.API.Controllers;
using Smartclean.Application.Interfaces.PricingAgent;
using Smartclean.Application.Services.PricingAgent;
using Smartclean.Contracts.DTO.PricingAgent;
using Smartclean.Domain.Constants;
using Xunit;

namespace Smartclean.UnitTests.PricingAgent;

public sealed class PricingRulesTests
{
    private static readonly DateOnly Day=new(2027,1,1);
    private static PricingProfile Profile=>new(1,15,20,90,0,10,20,30,35,Day,"test-wage");
    private static PricingScenario Scenario=>new(Guid.NewGuid(),1,"Fiktives Büro","intro",null,"office-a","gifhorn","office",
        true,true,20,0,20,0,true,[new("base","Boden","hour",false,2,10,60,1,null)]);
    private static CompetitorOffer Offer(string name,decimal amount,string basis="hour",string tax="net",decimal? vat=null)=>
        new(Guid.NewGuid(),name,"Fiktiv "+name,"gifhorn","office","office-a","test-quote",Day,null,"EUR",basis,amount,tax,vat,20,10,100,0,
            true,true,null,null,null,null,null,null,[],[]);
    private static MarketComparisonRequest Filter=>new("gifhorn","office","office-a",true,true,90);
    private static CompetitorOfferView View(CompetitorOffer offer)=>new(offer,false,Day.ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc));

    [Fact]
    public void NoFinalRatesOrWagesArePreset()
    {
        var result=PricingRules.Calculate(PricingRules.EmptyProfile,Scenario with {ProfileRevision=0},Day);
        Assert.Equal("incomplete",result.State);
        Assert.Null(result.ProposedNet);
        Assert.Contains("grossHourlyWage",result.MissingFields);
        Assert.Null(PricingRules.EmptyProfile.IntroductionHourlyNet);
    }
    [Fact]
    public void LaborBurdenAndProductiveTimeAndMarginAreCalculatedCorrectly()
    {
        var input=PricingRules.ValidateScenario(Scenario,true);
        var result=PricingRules.Calculate(Profile,input,Day);
        Assert.Equal(20m,result.BasePersonHours);
        Assert.Equal(20m,result.EffectiveLaborHourly);
        Assert.Equal(460m,result.TotalCostNet);
        Assert.Equal(511.12m,result.MinimumNet);
        Assert.Equal(575m,result.TargetNet);
        Assert.Equal(600m,result.ProposedNet);
        Assert.Equal(140m,result.ContributionNet);
        Assert.Equal(23.33m,result.MarginPercent);
        Assert.Equal("ready",result.State);
    }
    [Fact]
    public void ReserveAndExtraAreIndependentAndCalculatedWithoutDoubleCounting()
    {
        var input=Scenario with {Tasks=[Scenario.Tasks[0],new("glass","Fenster","item",true,1,2,30,2,10)]};
        var result=PricingRules.Calculate(Profile with {ReservePercent=10},PricingRules.ValidateScenario(input,true),Day);
        Assert.Equal(20m,result.BasePersonHours);Assert.Equal(1m,result.ExtraPersonHours);
        var extra=Assert.Single(result.Lines,x=>x.IsExtra);
        Assert.Equal(20m,extra.ProposedPrice);
        Assert.Equal(result.TotalCostNet,result.Lines.Sum(x=>x.TotalCost));
        Assert.Equal("below_minimum",result.State);
        Assert.Contains("glass.below_minimum",result.Warnings);
    }
    [Fact]
    public void MissingExtraPriceIsNotFreeAndLowBasePriceIsBlocked()
    {
        var input=Scenario with {Tasks=[Scenario.Tasks[0],new("extra","Sonderleistung","visit",true,1,1,30,0,null)]};
        var incomplete=PricingRules.Calculate(Profile,PricingRules.ValidateScenario(input,true),Day);
        Assert.Contains("extra.extraPriceNetPerUnit",incomplete.MissingFields);
        Assert.Null(incomplete.ProposedNet);
        var lower=PricingRules.Calculate(Profile with {IntroductionHourlyNet=20},Scenario,Day);
        Assert.Equal("below_minimum",lower.State);
        Assert.Contains("base_below_minimum",lower.Warnings);
    }
    [Fact]
    public void CostPlusUsesRevenueMarginAndMissingInputsBlockApproval()
    {
        var request=Scenario with {RateMode="cost_plus",InputsConfirmed=false};
        var result=PricingRules.Calculate(Profile,PricingRules.ValidateScenario(request,true),Day);
        Assert.Equal(28.75m,result.BaseHourlyNet);
        Assert.Equal(20m,result.MarginPercent);
        Assert.Equal("review",result.State);
        Assert.Contains("inputs_not_confirmed",result.Warnings);
        Assert.Equal("review",PricingRules.Calculate(Profile with {WageVerifiedOn=Day.AddDays(-91)},Scenario,Day).State);
    }
    [Fact]
    public void NegativeCostsMalformedScopeAndMissingDurationAreRejectedOrIncomplete()
    {
        Assert.Throws<PricingFailure>(()=>PricingRules.ValidateScenario(Scenario with {MonthlyTravelCost=-1},true));
        Assert.Throws<PricingFailure>(()=>PricingRules.ValidateScenario(Scenario with {Title="Actual company"},true));
        Assert.Throws<PricingFailure>(()=>PricingRules.ValidateScenario(Scenario with {Tasks=[Scenario.Tasks[0] with {VisitsPerMonth=0}]},true));
        Assert.Throws<PricingFailure>(()=>PricingRules.ValidateProfile(new(1,15,20,0,0,20,10,27,30,Day,"test"),Day));
        var result=PricingRules.Calculate(Profile,Scenario with {Tasks=[Scenario.Tasks[0] with {MinutesPerUnit=null}]},Day);
        Assert.Equal("incomplete",result.State);
    }
    [Fact]
    public void ComparableGrossMonthlyAndHourlyOffersNormalizeWithoutStarsAsMultiplier()
    {
        var a=Offer("a",30) with {RatingStars=3,RatingCount=4,RatingObservedOn=Day,RatingSourceReference="test-rating"};
        var b=Offer("b",714,"month","gross",19);
        var c=Offer("c",35) with {RatingStars=5,RatingCount=20,RatingObservedOn=Day,RatingSourceReference="test-rating"};
        var rows=new[]{a,b,c}.Select(x=>View(PricingRules.ValidateOffer(x,true,Day))).ToArray();
        var result=PricingRules.Compare(rows,Filter,Day);
        Assert.Equal(3,result.ComparableCompanies);
        Assert.Equal(30m,result.MedianHourlyNet);
        Assert.Equal(35m,result.MaximumHourlyNet);
        Assert.Contains(result.Offers,x=>x.CompanyName=="Fiktiv a"&&x.RatingStars==3&&x.EffectiveHourlyNet==30);
    }
    [Fact]
    public void MinimumVisitHoursAndUnknownTaxAndScopeAreHandled()
    {
        var a=Offer("a",25) with {MonthlyPersonHours=10,MonthlyVisits=10,MinimumHoursPerVisit=2};
        var b=Offer("b",25,"hour","unknown");
        var c=Offer("c",25) with {TravelIncluded=false};
        var result=PricingRules.Compare([View(a),View(b),View(c)],Filter,Day);
        Assert.Equal(50m,result.MinimumHourlyNet);
        Assert.Equal(1,result.ComparableCompanies);
        Assert.Null(result.MedianHourlyNet);
        Assert.Contains(result.Offers,x=>x.ExclusionReason=="tax_unknown");
        Assert.Contains(result.Offers,x=>x.ExclusionReason=="scope_mismatch");
    }
    [Fact]
    public void LatestPerCompanyAndExpiryPreventFalseMarketSample()
    {
        var a=Offer("a",30) with {ObservedOn=Day.AddDays(-1)};
        var latest=Offer("a",32) with {ValidUntil=Day};
        var b=Offer("b",29);
        var result=PricingRules.Compare([View(a),View(latest),View(b)],Filter,Day);
        Assert.Equal(2,result.ComparableCompanies);
        Assert.Null(result.MedianHourlyNet);
        var withdrawn=View(latest) with {Withdrawn=true};
        result=PricingRules.Compare([View(a),withdrawn,View(b)],Filter,Day.AddDays(1));
        Assert.Equal(1,result.ComparableCompanies);
    }
    [Fact]
    public void RecommendationNeverOverridesCostFloorAndRequiresCurrentRevision()
    {
        var low=PricingRules.Calculate(Profile with {IntroductionHourlyNet=20},Scenario,Day);
        var calc=new PricingCalculation(Guid.NewGuid(),Scenario,low,"draft",DateTime.UtcNow,null,null);
        var market=PricingRules.Compare([View(Offer("a",20)),View(Offer("b",21)),View(Offer("c",22))],Filter,Day);
        Assert.Equal("raise_or_reduce_scope",PricingRules.Recommend(calc,market,1).Recommendation);
        Assert.Equal("recalculate",PricingRules.Recommend(calc,market,2).Recommendation);
    }
    [Fact]
    public void ApiIsRestrictedToSuperAdmin()
    {
        var auth=Assert.Single(typeof(PricingAgentController).GetCustomAttributes(typeof(AuthorizeAttribute),false).Cast<AuthorizeAttribute>());
        Assert.Equal(AppRoles.SuperAdmin,auth.Roles);
    }
}
