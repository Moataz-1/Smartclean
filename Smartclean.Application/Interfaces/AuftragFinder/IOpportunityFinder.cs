using Smartclean.Contracts.DTO.AuftragFinder;

namespace Smartclean.Application.Interfaces.AuftragFinder;

public sealed record OpportunitySettings(bool AllowSynthetic,int SyntheticDailyAiLimit);
public sealed class OpportunityFailure(int status,string message) : Exception(message)
{
    public int Status { get; }=status;
}
public interface IOpportunityDataSource
{
    string Code { get; }
    Task<OpportunityImportRequest> CollectSyntheticDayAsync(DateOnly day,long policyId,CancellationToken ct);
}
public interface IOpportunityAnalysisProvider
{
    string Code { get; }
    Task<string> AnalyzeSyntheticAsync(OpportunityView input,CancellationToken ct);
}
public interface IOpportunityFinder
{
    Task<OpportunityCatalog> CatalogAsync(CancellationToken ct);
    Task<OpportunityCriteria> CriteriaAsync(CancellationToken ct);
    Task SetCriteriaAsync(OpportunityCriteriaRequest request,CancellationToken ct);
    Task SetPolicyAsync(string sourceCode,OpportunityPolicyRequest request,string actor,CancellationToken ct);
    Task<OpportunityImportResult> ImportAsync(OpportunityImportRequest request,string actor,CancellationToken ct);
    Task<OpportunityPage<OpportunityView>> ListAsync(string? region,string? eligibility,string? status,int page,int size,CancellationToken ct);
    Task<OpportunityView> GetAsync(long id,CancellationToken ct);
    Task QualifyAsync(long id,OpportunityQualificationRequest request,string actor,CancellationToken ct);
    Task SetStatusAsync(long id,OpportunityStatusRequest request,string actor,CancellationToken ct);
    Task<OpportunityPage<OpportunityEvent>> HistoryAsync(long id,int page,int size,CancellationToken ct);
    Task<OpportunitySummary> SummaryAsync(CancellationToken ct);
    Task<OpportunityPage<OpportunityAlert>> AlertsAsync(bool? seen,int page,int size,CancellationToken ct);
    Task AcknowledgeAsync(long alertId,CancellationToken ct);
    Task<OpportunityDraft> PrepareDraftAsync(long id,OpportunityDraftRequest request,string actor,CancellationToken ct);
    Task<OpportunityDraft> DecideDraftAsync(long draftId,OpportunityDraftDecisionRequest request,string actor,CancellationToken ct);
    Task<OpportunityPage<OpportunityDraft>> DraftsAsync(long id,int page,int size,CancellationToken ct);
    Task<OpportunityAiResult> AnalyzeAsync(long id,OpportunityAiRequest request,CancellationToken ct);
    Task<OpportunitySchedule> ScheduleAsync(CancellationToken ct);
    Task SetScheduleAsync(OpportunityScheduleRequest request,CancellationToken ct);
    Task<OpportunityRun?> RunDailyAsync(DateTime utcNow,CancellationToken ct);
    Task<OpportunityRetentionResult> RetainAsync(CancellationToken ct);
}
