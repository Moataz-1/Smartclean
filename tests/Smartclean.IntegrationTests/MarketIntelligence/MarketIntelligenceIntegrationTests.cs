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
            TRUNCATE marketintelligence.collection_runs,marketintelligence.lead_assessments,
              marketintelligence.lead_events,marketintelligence.leads,marketintelligence.review_signals,
              marketintelligence.offer_observations,marketintelligence.ai_runs,marketintelligence.ai_daily_quotas,
              marketintelligence.field_evidence,marketintelligence.evidence,
              marketintelligence.source_identities,marketintelligence.competitors,
              marketintelligence.organization_sites,marketintelligence.organizations RESTART IDENTITY;
            DELETE FROM marketintelligence.source_policies WHERE version>1;
            UPDATE marketintelligence.sources SET enabled=false;
            UPDATE marketintelligence.schedule SET enabled=false,weekday=1,hour=9;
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

    private static Task ApproveWorkflow(MarketIntelligenceRepository repo) =>
        repo.SetPolicyAsync("synthetic",new(true,10,"Synthetische Ableitungsfreigabe",true,true),"test-superadmin",Ct);

    private static MarketEvidenceRequest Evidence(long org,long site) =>
        new(org,site,Guid.NewGuid(),"synthetic",true,"Fiktive strukturierte Beobachtung",DateTimeOffset.UtcNow.AddMinutes(-1));

    private static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")));

    private async Task<(long Org,long Site)> Competitor(MarketIntelligenceRepository repo)
    {
        await repo.ImportAsync(Import(Row()),"test",Ct);
        var org=Assert.Single((await repo.GetCompetitorsAsync(null,true,1,50,Ct)).Data);
        var site=Assert.Single((await repo.GetSitesAsync(org.Id,1,50,Ct))!.Data);
        return (org.Id,site.Id);
    }

    [Fact]
    public async Task ReviewsRequireDerivedRightsAndUseValidEvidence()
    {
        await ResetAsync();
        await using var db=database.CreateDbContext();
        var repo=Repo(db);
        await Approve(repo);
        var pair=await Competitor(repo);
        var request=new MarketReviewRequest(Evidence(pair.Org,pair.Site),3,["quality","communication"]);
        Assert.Equal(403,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.RecordReviewAsync(request,"test",Ct))).Status);
        await ResetAsync();
        await ApproveWorkflow(repo);
        pair=await Competitor(repo);
        request=request with { Evidence=Evidence(pair.Org,pair.Site) };
        var first=await repo.RecordReviewAsync(request,"test",Ct);
        Assert.False(first.Repeated);
        Assert.True((await repo.RecordReviewAsync(request,"test",Ct)).Repeated);
        Assert.Equal(409,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.RecordReviewAsync(request with { Stars=2 },"test",Ct))).Status);
        Assert.Equal(400,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.RecordReviewAsync(request with { Stars=5 },"test",Ct))).Status);
        Assert.Equal(pair.Org,Assert.Single((await repo.GetCompetitorsAsync(null,true,1,50,Ct)).Data).Id);
        var analysis=await repo.AnalyzeMarketAsync("gifhorn",Today.AddDays(-1),Today.AddDays(1),Ct);
        Assert.Equal(1,analysis.ReviewSampleSize);
        Assert.Collection(analysis.Categories,x=>Assert.Equal(1,x.Count),x=>Assert.Equal(1,x.Count));
        Assert.All(analysis.Categories,x=>Assert.Contains(first.Id,x.EvidenceIds));
        Assert.Empty((await repo.ReviewsAsync("hannover",1,20,Ct)).Data);
        await repo.SetPolicyAsync("synthetic",new(false,10,"Widerruf",false),"test",Ct);
        Assert.Empty((await repo.ReviewsAsync(null,1,20,Ct)).Data);
        Assert.Equal(0,(await repo.AnalyzeMarketAsync(null,Today.AddDays(-1),Today.AddDays(1),Ct)).ReviewSampleSize);
    }

    [Fact]
    public async Task LeadImportCountsCompaniesAndExcludesCompetitorsAndSectors()
    {
        await ResetAsync();
        await using var db=database.CreateDbContext();
        var repo=Repo(db);
        await ApproveWorkflow(repo);
        var row=Row() with { Website="https://synthetic.example.invalid" };
        var second=row with { SiteKey=Guid.NewGuid(),RecordKey=Guid.NewGuid(),RegionCode="wolfsburg" };
        Assert.Equal(2,(await repo.ImportLeadsAsync(Import(row,second),"test",Ct)).CreatedRecords);
        Assert.Equal(2,(await repo.ImportLeadsAsync(Import(row,second),"test",Ct)).RepeatedRecords);
        var page=await repo.LeadsAsync(null,1,1,Ct);
        Assert.Equal(2,page.TotalSites);
        Assert.Equal(1,page.UniqueCompanies);
        Assert.Equal("gifhorn",Assert.Single(page.Data).RegionCode);
        Assert.Equal(60,page.Data[0].Score.Total);
        Assert.Empty((await repo.GetCompetitorsAsync(null,null,1,50,Ct)).Data);
        Assert.Equal(400,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.ImportLeadsAsync(
            Import(Row() with { SectorCode="restaurant" }),"test",Ct))).Status);
        Assert.Equal(409,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.ImportAsync(
            Import(row with { RecordKey=Guid.NewGuid() }),"test",Ct))).Status);
    }

    [Fact]
    public async Task LeadScoreUsesCurrentAssessmentAndContactBlockIsPermanent()
    {
        await ResetAsync();
        await using var db=database.CreateDbContext();
        var repo=Repo(db);
        await ApproveWorkflow(repo);
        await repo.ImportLeadsAsync(Import(Row()),"test",Ct);
        var lead=Assert.Single((await repo.LeadsAsync(null,1,20,Ct)).Data);
        var request=new MarketLeadAssessmentRequest(Evidence(lead.OrganizationId,lead.SiteId),"confirmed","fit",
            "office@example.invalid","+49 000 123",true);
        var evidence=await repo.RecordAssessmentAsync(lead.Id,request,"test",Ct);
        Assert.True((await repo.RecordAssessmentAsync(lead.Id,request,"test",Ct)).Repeated);
        lead=Assert.Single((await repo.LeadsAsync(null,1,20,Ct)).Data);
        Assert.Equal(100,lead.Score.Total);
        Assert.Equal(evidence.Id,lead.Score.AssessmentEvidenceId);
        Assert.Equal("office@example.invalid",lead.PublicBusinessEmail);
        await repo.ChangeLeadStatusAsync(lead.Id,new("verified",0,false,"Prüfung abgeschlossen"),"test",Ct);
        await repo.ChangeLeadStatusAsync(lead.Id,new("contact_planned",1,false,"Manuelle Planung"),"test",Ct);
        await repo.ChangeLeadStatusAsync(lead.Id,new("contact_planned",2,true,"Widerspruch"),"test",Ct);
        Assert.Equal(409,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.ChangeLeadStatusAsync(lead.Id,
            new("contacted",3,true,"Nicht erlaubt"),"test",Ct))).Status);
        Assert.Equal(409,(await Assert.ThrowsAsync<MarketFailure>(()=>repo.ChangeLeadStatusAsync(lead.Id,
            new("contact_planned",3,false,"Nicht erlaubt"),"test",Ct))).Status);
        var history=await repo.LeadHistoryAsync(lead.Id,1,20,Ct);
        Assert.Equal(4,history.TotalCount);
        lead=Assert.Single((await repo.LeadsAsync(null,1,20,Ct)).Data);
        Assert.True(lead.ContactBlocked);
        Assert.Equal("blocked",lead.Score.Priority);
        Assert.Null(lead.PublicBusinessEmail);
        // A newly reviewed unknown assessment must not inherit the previous high score.
        await repo.RecordAssessmentAsync(lead.Id,request with { Evidence=Evidence(lead.OrganizationId,lead.SiteId),
            Need="unknown",CapacityFit="unknown",PublicBusinessEmail=null,PublicBusinessPhone=null },"test",Ct);
        lead=Assert.Single((await repo.LeadsAsync(null,1,20,Ct)).Data);
        Assert.Equal(60,lead.Score.Total);
        Assert.Equal("unknown",lead.NeedStatus);
    }

    [Fact]
    public async Task OfferReportKeepsPriceBasesSeparateAndUnknownsUnpriced()
    {
        await ResetAsync();
        await using var db=database.CreateDbContext();
        var repo=Repo(db);
        await ApproveWorkflow(repo);
        var pair=await Competitor(repo);
        var offer=new MarketOfferRequest(Evidence(pair.Org,pair.Site),"Büroreinigung",500m,"EUR","net","month","monthly",100m,6);
        await repo.RecordOfferAsync(offer,"test",Ct);
        await repo.RecordOfferAsync(offer with { Evidence=Evidence(pair.Org,pair.Site),Amount=700m },"test",Ct);
        await repo.RecordOfferAsync(offer with { Evidence=Evidence(pair.Org,pair.Site),TaxBasis="gross" },"test",Ct);
        await repo.RecordOfferAsync(offer with { Evidence=Evidence(pair.Org,pair.Site),Amount=null },"test",Ct);
        var offers=await repo.OffersAsync(null,1,20,Ct);
        Assert.Equal(4,offers.TotalCount);
        Assert.Single(offers.Data,x=>x.Amount is null);
        var month=new DateOnly(Today.Year,Today.Month,1);
        var report=await repo.ReportAsync("month",month,null,Ct);
        Assert.Collection(report.Offers,x=>Assert.Equal("net",x.TaxBasis),x=>Assert.Equal("gross",x.TaxBasis));
        var net=Assert.Single(report.Offers,x=>x.TaxBasis=="net");
        Assert.Equal(2,net.SampleSize);
        Assert.Equal(600m,net.Average);
    }

    [Fact]
    public async Task RetentionRemovesRevokedEvidenceAndNeverRevivesOldRecords()
    {
        await ResetAsync();
        await using var db=database.CreateDbContext();
        var repo=Repo(db);
        await ApproveWorkflow(repo);
        var pair=await Competitor(repo);
        await repo.RecordReviewAsync(new(Evidence(pair.Org,pair.Site),2,["quality"]),"test",Ct);
        await repo.SetPolicyAsync("synthetic",new(false,10,"Widerruf",false),"test",Ct);
        var retained=await repo.RetainAsync(Ct);
        Assert.Equal(2,retained.EvidenceRemoved);
        Assert.Equal(1,retained.SitesRemoved);
        Assert.Equal(1,retained.OrganizationsRemoved);
        Assert.Equal(0,(await repo.RetainAsync(Ct)).EvidenceRemoved);
        Assert.Empty((await repo.GetCompetitorsAsync(null,null,1,20,Ct)).Data);
    }

    [Fact]
    public async Task ScheduleIsDisabledByDefaultAndWeeklyRunIdempotent()
    {
        await ResetAsync();
        await using var db=database.CreateDbContext();
        var repo=Repo(db);
        var utc=new DateTime(2026,12,28,12,0,0,DateTimeKind.Utc);
        Assert.False((await repo.GetScheduleAsync(Ct)).Enabled);
        Assert.Null(await repo.RunWeeklyAsync(utc,Ct));
        await repo.SetScheduleAsync(new(true,1,9),Ct);
        var first=await repo.RunWeeklyAsync(utc,Ct);
        Assert.NotNull(first);
        Assert.Equal("local_checks_completed",first!.Status);
        var again=await repo.RunWeeklyAsync(utc,Ct);
        Assert.Equal(first,again);
        Assert.Null(await repo.RunWeeklyAsync(utc.AddHours(-9),Ct));
    }

    [Fact]
    public async Task WeeklySyntheticCollectionRequiresRightsAndDoesNotDuplicateCompanies()
    {
        await ResetAsync();
        await using var db=database.CreateDbContext();
        var repo=Repo(db);
        await ApproveWorkflow(repo);
        await repo.SetScheduleAsync(new(true,1,9),Ct);
        var utc=new DateTime(2026,12,28,12,0,0,DateTimeKind.Utc);
        var run=await repo.RunWeeklyAsync(utc,Ct);
        Assert.NotNull(run);
        Assert.Equal("synthetic_collection_completed",run!.Status);
        Assert.Equal(4,run.ProcessedRecords);
        Assert.Equal(run,await repo.RunWeeklyAsync(utc,Ct));
        Assert.Equal(4,(await repo.LeadsAsync(null,1,50,Ct)).UniqueCompanies);
        var second=await repo.RunWeeklyAsync(utc.AddDays(7),Ct);
        Assert.Equal(4,second!.ProcessedRecords);
        Assert.Equal(4,(await repo.LeadsAsync(null,1,50,Ct)).UniqueCompanies);
    }
}
