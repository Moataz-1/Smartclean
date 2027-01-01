using Smartclean.Contracts.DTO.MarketIntelligence;

namespace Smartclean.Application.Interfaces.MarketIntelligence;

public partial interface IMarketIntelligence
{
    Task<MarketImportResult> ImportLeadsAsync(MarketImportRequest request, string actor, CancellationToken ct);
    Task<MarketRecordedEvidence> RecordReviewAsync(MarketReviewRequest request, string actor, CancellationToken ct);
    Task<MarketRecordedEvidence> RecordOfferAsync(MarketOfferRequest request, string actor, CancellationToken ct);
    Task<MarketRecordedEvidence> RecordAssessmentAsync(long leadId, MarketLeadAssessmentRequest request, string actor, CancellationToken ct);
    Task<MarketPage<MarketReviewSignal>> ReviewsAsync(string? region, int page, int size, CancellationToken ct);
    Task<MarketPage<MarketOfferObservation>> OffersAsync(string? region, int page, int size, CancellationToken ct);
    Task<MarketAnalysis> AnalyzeMarketAsync(string? region, DateOnly from, DateOnly toExclusive, CancellationToken ct);
    Task<MarketLeadPage> LeadsAsync(string? region, int page, int size, CancellationToken ct);
    Task ChangeLeadStatusAsync(long leadId, MarketLeadStatusRequest request, string actor, CancellationToken ct);
    Task<MarketPage<MarketLeadEvent>> LeadHistoryAsync(long leadId, int page, int size, CancellationToken ct);
    Task<MarketReport> ReportAsync(string period, DateOnly start, string? region, CancellationToken ct);
    Task<MarketRetentionResult> RetainAsync(CancellationToken ct);
    Task<MarketSchedule> GetScheduleAsync(CancellationToken ct);
    Task SetScheduleAsync(MarketScheduleRequest request, CancellationToken ct);
    Task<MarketCollectionRun?> RunWeeklyAsync(DateTime utcNow, CancellationToken ct);
}

// Explicit local adapter boundary. No URL fetching, network or raw content.
public interface IMarketDataSource
{
    string Code { get; }
    Task<MarketImportRequest> CollectSyntheticWeekAsync(DateOnly weekStart,CancellationToken ct);
}
