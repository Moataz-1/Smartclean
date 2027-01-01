using Microsoft.EntityFrameworkCore;
using Smartclean.Application.Interfaces.MarketIntelligence;
using Smartclean.Application.Services.MarketIntelligence;
using Smartclean.Contracts.DTO.MarketIntelligence;
using Smartclean.infrastructure.Data;
using Smartclean.infrastructure.Repositories.MarketIntelligence;
using Smartclean.IntegrationTests.Fixtures;

namespace Smartclean.IntegrationTests.MarketIntelligence;

// The unmerged Email-Agent branch upgrades xUnit v2 to v3. These tests
// deliberately use explicit cancellation tokens and no version-specific lifetime hooks.
#pragma warning disable xUnit1051

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class MarketIntelligenceIntegrationTests(PostgreSqlDatabaseFixture database)
{
    private static readonly CancellationToken Ct=CancellationToken.None;
    private static MarketIntelligenceRepository Repo(AppDbContext context, int limit=5, bool enabled=true) =>
        new(context,new(enabled,false,limit),new SyntheticMarketAnalysisProvider());
    private static MarketImportRow Row(string region="gifhorn") => new(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),
        "Fiktive Firma "+Guid.NewGuid().ToString("N"),"sme",region,"Büro","Testort",null,"Büroreinigung","Synthetische Testquelle");
    private static MarketImportRequest Import(params MarketImportRow[] rows) => new("synthetic",true,rows);
    private static Task Approve(MarketIntelligenceRepository repo) =>
        repo.SetPolicyAsync("synthetic",new(true,10,"Synthetische Rechteprüfung",true),"test-superadmin",Ct);

    private async Task ResetAsync()
    {
        await using var db=database.CreateDbContext();
        await db.Database.ExecuteSqlRawAsync("""
            TRUNCATE marketintelligence.ai_runs,marketintelligence.ai_daily_quotas,
              marketintelligence.field_evidence,marketintelligence.evidence,
              marketintelligence.source_identities,marketintelligence.competitors,
              marketintelligence.organization_sites,marketintelligence.organizations RESTART IDENTITY;
            DELETE FROM marketintelligence.source_policies WHERE version>1;
            UPDATE marketintelligence.sources SET enabled=false;
            """,Ct);
    }

    [Fact]
    public async Task SourcesDefaultDeniedAndGifhornFirst()
    {
        await ResetAsync();
        await using var db=database.CreateDbContext();
        var repo=Repo(db);
        var catalog=await repo.GetCatalogAsync(Ct);
        Assert.Equal("gifhorn",catalog.Regions[0].Code);
        Assert.All(catalog.Sources,x=>Assert.False(x.Enabled));
        Assert.Equal(403,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.ImportAsync(Import(Row()),"test",Ct))).Status);
        Assert.Equal(403,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.SetPolicyAsync("google_places",new(true,10,"Test",true),"test",Ct))).Status);
        await Approve(repo);
        Assert.Equal(403,(await Assert.ThrowsAsync<MarketFailure>(()=>Repo(db,enabled:false).ImportAsync(Import(Row()),"test",Ct))).Status);
    }

    [Fact]
    public async Task ImportDeduplicatesAndSupportsMultipleSitesAndPriority()
    {
        await ResetAsync();
        await using var db=database.CreateDbContext();
        var repo=Repo(db);
        await Approve(repo);
        var first=Row();
        var second=first with { SiteKey=Guid.NewGuid(),RecordKey=Guid.NewGuid(),RegionCode="wolfsburg",SiteLabel="Zweiter Standort" };
        var other=Row("hannover");
        Assert.Equal(3,(await repo.ImportAsync(Import(other,first,second),"test",Ct)).CreatedRecords);
        Assert.Equal(2,(await repo.ImportAsync(Import(first,second),"test",Ct)).RepeatedRecords);
        var page=await repo.GetCompetitorsAsync(null,null,1,1,Ct);
        Assert.Equal(2,page.TotalCount);
        var company=Assert.Single(page.Data);
        Assert.Equal(first.Name,company.Name);
        Assert.Equal(2,company.SiteCount);
        var sites=await repo.GetSitesAsync(company.Id,1,50,Ct);
        Assert.Equal(2,sites!.TotalCount);
        Assert.Equal("gifhorn",sites.Data[0].RegionCode);
        Assert.All(sites.Data,x=>Assert.True(x.EvidenceId>0));
        Assert.Single((await repo.GetCompetitorsAsync("wolfsburg",true,1,20,Ct)).Data);
        Assert.Equal(409,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.ImportAsync(Import(first with { Name="Andere Daten" }),"test",Ct))).Status);
        Assert.Equal(409,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.ImportAsync(Import(first with { OrganizationKey=Guid.NewGuid(),RecordKey=Guid.NewGuid() }),"test",Ct))).Status);
    }

    [Fact]
    public async Task BatchIsAtomicAndActiveRevisionPreventsLostUpdate()
    {
        await ResetAsync();
        await using var db=database.CreateDbContext();
        var repo=Repo(db);
        await Approve(repo);
        var a=Row();
        Assert.Equal(400,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.ImportAsync(Import(a,Row("invalid")),"test",Ct))).Status);
        Assert.Empty((await repo.GetCompetitorsAsync(null,null,1,20,Ct)).Data);
        await repo.ImportAsync(Import(a),"test",Ct);
        var company=Assert.Single((await repo.GetCompetitorsAsync(null,null,1,20,Ct)).Data);
        await repo.SetActiveAsync(company.Id,new(false,company.Revision),Ct);
        Assert.Equal(409,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.SetActiveAsync(company.Id,new(true,company.Revision),Ct))).Status);
        Assert.Empty((await repo.GetCompetitorsAsync(null,true,1,20,Ct)).Data);
        Assert.Single((await repo.GetCompetitorsAsync(null,false,1,20,Ct)).Data);
    }

    [Fact]
    public async Task NewVersionAndRevocationHidePreviousEvidence()
    {
        await ResetAsync();
        await using var db=database.CreateDbContext();
        var repo=Repo(db);
        await Approve(repo);
        var row=Row();
        await repo.ImportAsync(Import(row),"test",Ct);
        var company=Assert.Single((await repo.GetCompetitorsAsync(null,null,1,20,Ct)).Data);
        await Approve(repo);
        Assert.Empty((await repo.GetCompetitorsAsync(null,null,1,20,Ct)).Data);
        Assert.Null(await repo.GetSitesAsync(company.Id,1,20,Ct));
        await repo.ImportAsync(Import(row with { RecordKey=Guid.NewGuid() }),"test",Ct);
        Assert.Equal(company.Id,Assert.Single((await repo.GetCompetitorsAsync(null,null,1,20,Ct)).Data).Id);
        await repo.SetPolicyAsync("synthetic",new(false,10,"Freigabe entzogen",false),"test",Ct);
        Assert.Empty((await repo.GetCompetitorsAsync(null,null,1,20,Ct)).Data);
    }

    [Fact]
    public async Task LatestExpiredEvidenceDoesNotFallBackToOldFacts()
    {
        await ResetAsync();
        await using var db=database.CreateDbContext();
        var repo=Repo(db);
        await Approve(repo);
        var row=Row();
        await repo.ImportAsync(Import(row),"test",Ct);
        await repo.ImportAsync(Import(row with { RecordKey=Guid.NewGuid(),Services="Neue Angabe" }),"test",Ct);
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE marketintelligence.evidence SET retrieved_at_utc=now()-interval '2 days',
            expires_at_utc=now()-interval '1 day' WHERE id=(SELECT max(id) FROM marketintelligence.evidence)
            """,Ct);
        Assert.Empty((await repo.GetCompetitorsAsync(null,null,1,20,Ct)).Data);
    }

    [Fact]
    public async Task ConcurrentDuplicateImportCreatesOneRecord()
    {
        await ResetAsync();
        await using var setup=database.CreateDbContext();
        await Approve(Repo(setup));
        var request=Import(Row());
        async Task<MarketImportResult> Run()
        {
            await using var db=database.CreateDbContext();
            return await Repo(db).ImportAsync(request,"test",Ct);
        }
        var results=await Task.WhenAll(Run(),Run());
        Assert.Equal(1,results.Sum(x=>x.CreatedRecords));
        Assert.Equal(1,results.Sum(x=>x.RepeatedRecords));
    }

    [Fact]
    public async Task AiQuotaIsAtomicAndRepeatedKeyDoesNotConsumeAnotherRequest()
    {
        await ResetAsync();
        var key=Guid.NewGuid();
        async Task<int> Run(Guid id)
        {
            await using var db=database.CreateDbContext();
            try { await Repo(db,limit:1).AnalyzeFixtureAsync(id,Ct); return 200; }
            catch(MarketFailure e) { return e.Status; }
        }
        var results=await Task.WhenAll(Run(key),Run(key));
        Assert.All(results,x=>Assert.Equal(200,x));
        await using var db=database.CreateDbContext();
        var result=await Repo(db,limit:1).AnalyzeFixtureAsync(key,Ct);
        Assert.Equal("completed",result.Status);
        Assert.Equal("fixture-01",result.Finding!.EvidenceKey);
        Assert.Equal(429,await Run(Guid.NewGuid()));
        Assert.Equal(403,(await Assert.ThrowsAsync<MarketFailure>(()=>Repo(db,limit:0).AnalyzeFixtureAsync(Guid.NewGuid(),Ct))).Status);
    }

    [Fact]
    public async Task ConcurrentDistinctAiRequestsReserveOnlyOneSlot()
    {
        await ResetAsync();
        async Task<int> Run()
        {
            await using var db=database.CreateDbContext();
            try { await Repo(db,limit:1).AnalyzeFixtureAsync(Guid.NewGuid(),Ct); return 200; }
            catch(MarketFailure e) { return e.Status; }
        }
        var result=await Task.WhenAll(Run(),Run(),Run());
        Assert.Single(result,x=>x==200);
        Assert.Equal(2,result.Count(x=>x==429));
    }
}
