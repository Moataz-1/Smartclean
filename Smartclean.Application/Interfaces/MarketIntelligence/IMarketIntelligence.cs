using Smartclean.Contracts.DTO.MarketIntelligence;

namespace Smartclean.Application.Interfaces.MarketIntelligence;

public partial interface IMarketIntelligence
{
    Task<MarketCatalog> GetCatalogAsync(CancellationToken ct);
    Task SetPolicyAsync(string sourceCode, MarketPolicyRequest request, string actor, CancellationToken ct);
    Task<MarketImportResult> ImportAsync(MarketImportRequest request, string actor, CancellationToken ct);
    Task<MarketPage<MarketCompetitor>> GetCompetitorsAsync(string? regionCode, bool? active, int page, int size, CancellationToken ct);
    Task<MarketPage<MarketSite>?> GetSitesAsync(long id, int page, int size, CancellationToken ct);
    Task SetActiveAsync(long id, MarketCompetitorStatus request, CancellationToken ct);
    Task<MarketAiResult> AnalyzeFixtureAsync(Guid key, CancellationToken ct);
}

public interface IMarketAnalysisProvider
{
    string Code { get; }
    string Model { get; }
    Task<string> AnalyzeSyntheticFixtureAsync(CancellationToken ct);
}

public sealed class MarketFailure(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

public sealed record MarketSettings(bool AllowSyntheticImport, bool AllowManualImport, int SyntheticDailyLimit);
