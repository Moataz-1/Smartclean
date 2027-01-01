using Microsoft.EntityFrameworkCore;
using Smartclean.Application.Interfaces.AuftragFinder;
using Smartclean.Application.Services.AuftragFinder;
using Smartclean.Contracts.DTO.AuftragFinder;
using Smartclean.IntegrationTests.Fixtures;
using Smartclean.infrastructure.Data;
using Smartclean.infrastructure.Repositories.AuftragFinder;

namespace Smartclean.IntegrationTests.AuftragFinder;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class OpportunityFinderIntegrationTests(PostgreSqlDatabaseFixture database)
{
    private static readonly CancellationToken Ct=CancellationToken.None;
    private static OpportunityRepository Repository(AppDbContext db,int limit=1,bool enabled=true)=>
        new(db,new(enabled,limit),new SyntheticOpportunitySource(),new SyntheticOpportunityAnalysisProvider());
    private static async Task Reset(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            TRUNCATE auftragfinder.runs,auftragfinder.ai_runs,auftragfinder.ai_quotas,auftragfinder.drafts,auftragfinder.alerts,
                auftragfinder.events,auftragfinder.qualifications,auftragfinder.evidence,auftragfinder.opportunities RESTART IDENTITY;
            DELETE FROM auftragfinder.source_policies WHERE version>1;
            UPDATE auftragfinder.sources SET enabled=false;
            UPDATE auftragfinder.criteria SET max_contract_months=6,max_weekly_hours=NULL,min_deadline_days=7,revision=0;
            UPDATE auftragfinder.schedule SET enabled=false,hour=9;
            """);
    }
    private static Task Approve(IOpportunityFinder finder)=>finder.SetPolicyAsync("synthetic",new(true,30,"Testfreigabe",true),"test",Ct);
    private static OpportunityInput Row()
    {
        var key=Guid.NewGuid().ToString("N");
        return new(Guid.NewGuid(),"test-"+key,"TEST-"+key,"Fiktive Büroreinigung "+key,"Fiktiver Auftraggeber","gifhorn","Gifhorn",
            "office","90919200",DateTimeOffset.UtcNow.AddDays(14),6,10,true,[],1000,"EUR","net","total","https://example.invalid/"+key,"Testbeleg");
    }
    private static OpportunityImportRequest Batch(params OpportunityInput[] rows)=>new("synthetic",true,rows);
    private static async Task<OpportunityView> Single(IOpportunityFinder finder)=>Assert.Single((await finder.ListAsync(null,null,null,1,20,Ct)).Data);
    [Fact]
    public async Task DisabledAndUnapprovedSourcesAreDenied()
    {
        await using var db=database.CreateDbContext();await Reset(db);
        var disabled=Repository(db,enabled:false);
        Assert.Equal(403,(await Assert.ThrowsAsync<OpportunityFailure>(()=>disabled.CatalogAsync(Ct))).Status);
        var finder=Repository(db);
        Assert.All((await finder.CatalogAsync(Ct)).Sources,s=>Assert.False(s.Enabled));
        Assert.Null((await finder.CriteriaAsync(Ct)).MaxWeeklyHours);
        Assert.Equal(403,(await Assert.ThrowsAsync<OpportunityFailure>(()=>finder.ImportAsync(Batch(Row()),"test",Ct))).Status);
        Assert.Equal(403,(await Assert.ThrowsAsync<OpportunityFailure>(()=>finder.SetPolicyAsync("ted",new(true,30,"Test",true),"test",Ct))).Status);
    }
    [Fact]
    public async Task ImportIsAtomicIdempotentAndDoesNotMergeDuplicates()
    {
        await using var db=database.CreateDbContext();await Reset(db);
        var finder=Repository(db);await Approve(finder);var row=Row();
        Assert.Equal(new OpportunityImportResult(1,0,0),await finder.ImportAsync(Batch(row),"test",Ct));
        Assert.Equal(new OpportunityImportResult(0,0,1),await finder.ImportAsync(Batch(row),"test",Ct));
        Assert.Equal(409,(await Assert.ThrowsAsync<OpportunityFailure>(()=>finder.ImportAsync(Batch(row with {Title="Fiktiv verändert"}),"test",Ct))).Status);
        Assert.Equal(409,(await Assert.ThrowsAsync<OpportunityFailure>(()=>finder.ImportAsync(Batch(Row(),row with {ExternalKey="test-other",RecordKey=Guid.NewGuid()}),"test",Ct))).Status);
        Assert.Equal(row.ExternalKey,(await Single(finder)).ExternalKey);
    }
    [Fact]
    public async Task FitDependsOnCapacityEligibilityAndRequirementsNotBudget()
    {
        await using var db=database.CreateDbContext();await Reset(db);
        var finder=Repository(db);await Approve(finder);
        var row=Row();
        await finder.ImportAsync(Batch(row,Row() with {SectorCode="hotel"},Row() with {ContractMonths=12},Row() with {DeadlineUtc=DateTimeOffset.UtcNow.AddDays(-1)}),"test",Ct);
        var before=(await finder.ListAsync(null,"review",null,1,20,Ct)).Data;
        Assert.Contains("capacity_unknown",Assert.Single(before).Score.Reasons);
        await finder.SetCriteriaAsync(new(6,40,7,0),Ct);
        var eligible=Assert.Single((await finder.ListAsync(null,"eligible",null,1,20,Ct)).Data);
        Assert.Equal(100,eligible.Score.Total);
        Assert.Equal("not_calculated",eligible.Score.Profitability);
        Assert.Equal(3,(await finder.SummaryAsync(Ct)).Excluded);
        await finder.QualifyAsync(eligible.Id,new(eligible.EvidenceId,eligible.Revision,"not_met","Anforderungen fehlen"),"test",Ct);
        Assert.Equal("excluded",(await finder.GetAsync(eligible.Id,Ct)).Score.Eligibility);
    }
    [Fact]
    public async Task DraftsRequireCurrentQualifiedRevisionAndManualDecision()
    {
        await using var db=database.CreateDbContext();await Reset(db);
        var finder=Repository(db);await Approve(finder);await finder.SetCriteriaAsync(new(6,40,7,0),Ct);
        var row=Row();await finder.ImportAsync(Batch(row),"test",Ct);
        var current=await Single(finder);var id=current.Id;
        Assert.Equal(409,(await Assert.ThrowsAsync<OpportunityFailure>(()=>finder.PrepareDraftAsync(id,new(current.EvidenceId,current.Revision),"test",Ct))).Status);
        await finder.SetStatusAsync(id,new(current.EvidenceId,current.Revision,"review",false,"Prüfung"),"test",Ct);
        current=await Single(finder);
        await finder.SetStatusAsync(id,new(current.EvidenceId,current.Revision,"shortlisted",false,"Vorgemerkt"),"test",Ct);
        current=await Single(finder);
        var draft=await finder.PrepareDraftAsync(id,new(current.EvidenceId,current.Revision),"test",Ct);
        Assert.Equal("draft",draft.Decision);
        Assert.Equal("approved",(await finder.DecideDraftAsync(draft.Id,new("approved"),"test",Ct)).Decision);
        Assert.Equal("shortlisted",(await Single(finder)).Status);
        await finder.ImportAsync(Batch(row with {RecordKey=Guid.NewGuid(),WeeklyHours=11}),"test",Ct);
        Assert.Empty((await finder.DraftsAsync(id,1,20,Ct)).Data);
        Assert.Equal(404,(await Assert.ThrowsAsync<OpportunityFailure>(()=>finder.DecideDraftAsync(draft.Id,new("approved"),"test",Ct))).Status);
    }
    [Fact]
    public async Task AnalysisQuotaAndAlertAcknowledgementAreIdempotent()
    {
        await using var db=database.CreateDbContext();await Reset(db);
        var finder=Repository(db);await Approve(finder);await finder.ImportAsync(Batch(Row()),"test",Ct);
        var row=await Single(finder);
        var request=new OpportunityAiRequest(row.EvidenceId,Guid.NewGuid());
        var first=await finder.AnalyzeAsync(row.Id,request,Ct);
        var second=await finder.AnalyzeAsync(row.Id,request,Ct);
        Assert.Equal(first.Summary,second.Summary);
        Assert.Equal("review",first.Recommendation);
        Assert.Equal(429,(await Assert.ThrowsAsync<OpportunityFailure>(()=>finder.AnalyzeAsync(row.Id,request with {IdempotencyKey=Guid.NewGuid()},Ct))).Status);
        var alert=Assert.Single((await finder.AlertsAsync(false,1,20,Ct)).Data);
        await finder.AcknowledgeAsync(alert.Id,Ct);await finder.AcknowledgeAsync(alert.Id,Ct);
        Assert.Equal(0,(await finder.SummaryAsync(Ct)).UnreadAlerts);
    }
    [Fact]
    public async Task RevocationHidesAndDeletesEvidenceWithoutResurrection()
    {
        await using var db=database.CreateDbContext();await Reset(db);
        var finder=Repository(db);await Approve(finder);var row=Row();
        await finder.ImportAsync(Batch(row),"test",Ct);
        await finder.ImportAsync(Batch(row with {RecordKey=Guid.NewGuid()}),"test",Ct);
        await finder.SetPolicyAsync("synthetic",new(false,30,"Widerrufen",false),"test",Ct);
        Assert.Empty((await finder.ListAsync(null,null,null,1,20,Ct)).Data);
        var removed=await finder.RetainAsync(Ct);
        Assert.Equal(1,removed.OpportunitiesRemoved);Assert.Equal(2,removed.EvidenceRemoved);
        await Approve(finder);Assert.Empty((await finder.ListAsync(null,null,null,1,20,Ct)).Data);
    }
    [Fact]
    public async Task DailyRunDisabledByDefaultAndOnePerBerlinDay()
    {
        await using var db=database.CreateDbContext();await Reset(db);
        var finder=Repository(db);await Approve(finder);
        var now=DateTime.UtcNow;
        Assert.Null(await finder.RunDailyAsync(now,Ct));
        await finder.SetScheduleAsync(new(true,0),Ct);
        var first=await finder.RunDailyAsync(now,Ct);
        Assert.NotNull(first);Assert.Equal(4,first.Processed);
        Assert.Equal(first,await finder.RunDailyAsync(now,Ct));
        Assert.Equal(4,(await finder.SummaryAsync(Ct)).Total);
    }
}
