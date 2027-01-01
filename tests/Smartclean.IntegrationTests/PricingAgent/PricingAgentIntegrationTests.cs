using Microsoft.EntityFrameworkCore;
using Smartclean.Application.Interfaces.PricingAgent;
using Smartclean.Contracts.DTO.PricingAgent;
using Smartclean.IntegrationTests.Fixtures;
using Smartclean.infrastructure.Data;
using Smartclean.infrastructure.Repositories.PricingAgent;
using Xunit;

namespace Smartclean.IntegrationTests.PricingAgent;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class PricingAgentIntegrationTests(PostgreSqlDatabaseFixture database)
{
    private static readonly CancellationToken Ct=CancellationToken.None;
    private static DateOnly Today=>DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")));
    private static PricingRepository Repository(AppDbContext db,bool enabled=true)=>new(db,new(enabled,true));
    private static Task Reset(AppDbContext db)=>db.Database.ExecuteSqlRawAsync("""
        TRUNCATE pricingagent.calculations,pricingagent.offers;
        DELETE FROM pricingagent.profile_versions WHERE revision>0;
        """);
    private static PricingProfileRequest Profile(int revision=0)=>new(revision,15,20,90,0,10,20,30,35,Today,"test-wage");
    private static PricingScenario Scenario(int revision=1)=>new(Guid.NewGuid(),revision,"Fiktives Büro","intro",null,"office-a","gifhorn","office",
        true,true,20,0,20,0,true,[new("base","Boden","hour",false,2,10,60,1,null)]);
    private static CompetitorOffer Offer(string name,decimal amount)=>new(Guid.NewGuid(),name,"Fiktiv "+name,"gifhorn","office","office-a",
        "test-quote",Today,null,"EUR","hour",amount,"net",null,20,10,100,0,true,true,null,null,null,null,null,null,[],[]);
    private static MarketComparisonRequest Filter=>new("gifhorn","office","office-a",true,true,90);

    [Fact]
    public async Task DisabledAndUnsetPricesDoNotCreateQuotes()
    {
        await using var db=database.CreateDbContext();await Reset(db);
        var disabled=Repository(db,false);
        Assert.Equal(403,(await Assert.ThrowsAsync<PricingFailure>(()=>disabled.ProfileAsync(Ct))).Status);
        var repo=Repository(db);var profile=await repo.ProfileAsync(Ct);
        Assert.Equal(0,profile.Revision);Assert.Null(profile.StandardHourlyNet);
        var saved=await repo.SaveAsync(Scenario(0),"test",Ct);
        Assert.Equal("incomplete",saved.Result.State);
        Assert.Equal(409,(await Assert.ThrowsAsync<PricingFailure>(()=>repo.DecideAsync(saved.Id,new("approved","Test"),"test",Ct))).Status);
    }
    [Fact]
    public async Task VersionedProfileAndIdempotentCalculationPreserveHistory()
    {
        await using var db=database.CreateDbContext();await Reset(db);
        var repo=Repository(db);
        Assert.Equal(1,(await repo.SetProfileAsync(Profile(),"test",Ct)).Revision);
        Assert.Equal(409,(await Assert.ThrowsAsync<PricingFailure>(()=>repo.SetProfileAsync(Profile(),"test",Ct))).Status);
        var request=Scenario();var saved=await repo.SaveAsync(request,"test",Ct);
        Assert.Equal(600m,saved.Result.ProposedNet);
        Assert.Equal(saved.Id,(await repo.SaveAsync(request,"test",Ct)).Id);
        Assert.Equal(409,(await Assert.ThrowsAsync<PricingFailure>(()=>repo.SaveAsync(request with {Title="Fiktiv geändert"},"test",Ct))).Status);
        Assert.Equal(2,(await repo.SetProfileAsync(Profile(1) with {IntroductionHourlyNet=32},"test",Ct)).Revision);
        Assert.Equal(600m,(await repo.GetAsync(saved.Id,Ct)).Result.ProposedNet);
        Assert.Equal(409,(await Assert.ThrowsAsync<PricingFailure>(()=>repo.DecideAsync(saved.Id,new("approved","Test"),"test",Ct))).Status);
        Assert.Equal("recalculate",(await repo.RecommendAsync(saved.Id,90,Ct)).Recommendation);
    }
    [Fact]
    public async Task RegularApprovalIsManualAndDoesNotMutatePricingProfile()
    {
        await using var db=database.CreateDbContext();await Reset(db);
        var repo=Repository(db);await repo.SetProfileAsync(Profile(),"test",Ct);
        var saved=await repo.SaveAsync(Scenario(),"test",Ct);
        var decision=await repo.DecideAsync(saved.Id,new("approved","Manuelle Prüfung"),"test",Ct);
        Assert.Equal("approved",decision.Decision);Assert.Equal("Manuelle Prüfung",decision.DecisionReason);
        Assert.Equal(decision.Id,(await repo.DecideAsync(saved.Id,new("approved","Test"),"test",Ct)).Id);
        Assert.Equal(409,(await Assert.ThrowsAsync<PricingFailure>(()=>repo.DecideAsync(saved.Id,new("rejected","Test"),"test",Ct))).Status);
        Assert.Equal(1,(await repo.ProfileAsync(Ct)).Revision);
    }
    [Fact]
    public async Task OfferEvidenceDeduplicationComparisonAndWithdrawal()
    {
        await using var db=database.CreateDbContext();await Reset(db);
        var repo=Repository(db);
        var a=Offer("a",30) with {ObservedOn=Today.AddDays(-1)};
        var latest=Offer("a",32);
        await repo.StoreOfferAsync(a,"test",Ct);await repo.StoreOfferAsync(latest,"test",Ct);
        await repo.StoreOfferAsync(Offer("b",29),"test",Ct);await repo.StoreOfferAsync(Offer("c",35),"test",Ct);
        Assert.Equal(latest.RecordKey,(await repo.StoreOfferAsync(latest,"test",Ct)).Offer.RecordKey);
        Assert.Equal(409,(await Assert.ThrowsAsync<PricingFailure>(()=>repo.StoreOfferAsync(latest with {Amount=33},"test",Ct))).Status);
        var result=await repo.CompareAsync(Filter,Ct);
        Assert.Equal(3,result.ComparableCompanies);Assert.Equal(32m,result.MedianHourlyNet);
        await repo.WithdrawOfferAsync(latest.RecordKey,"test",Ct);
        Assert.True((await repo.GetOfferAsync(latest.RecordKey,Ct)).Withdrawn);
        result=await repo.CompareAsync(Filter,Ct);
        Assert.Equal(2,result.ComparableCompanies);Assert.Null(result.MedianHourlyNet);
    }
    [Fact]
    public async Task ComparisonDoesNotSetRateOrAllowUnprofitableApproval()
    {
        await using var db=database.CreateDbContext();await Reset(db);
        var repo=Repository(db);await repo.SetProfileAsync(Profile() with {IntroductionHourlyNet=20},"test",Ct);
        foreach(var name in new[]{"a","b","c"})await repo.StoreOfferAsync(Offer(name,18),"test",Ct);
        var calc=await repo.SaveAsync(Scenario(),"test",Ct);
        Assert.Equal("below_minimum",calc.Result.State);
        Assert.Equal(409,(await Assert.ThrowsAsync<PricingFailure>(()=>repo.DecideAsync(calc.Id,new("approved","Test"),"test",Ct))).Status);
        var recommendation=await repo.RecommendAsync(calc.Id,90,Ct);
        Assert.Equal("raise_or_reduce_scope",recommendation.Recommendation);
        Assert.Equal(18m,recommendation.MarketMedianHourlyNet);
        Assert.Equal(20m,(await repo.ProfileAsync(Ct)).IntroductionHourlyNet);
    }
}
