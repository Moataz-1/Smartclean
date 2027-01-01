using Smartclean.Contracts.DTO.PricingAgent;

namespace Smartclean.Application.Interfaces.PricingAgent;

public sealed record PricingAgentSettings(bool Enabled,bool SyntheticOnly);
public sealed class PricingFailure(int status,string message):Exception(message)
{
    public int Status { get; }=status;
}
public interface IPricingAgent
{
    Task<PricingProfile> ProfileAsync(CancellationToken ct);
    Task<PricingProfile> SetProfileAsync(PricingProfileRequest request,string actor,CancellationToken ct);
    Task<PricingResult> PreviewAsync(PricingScenario scenario,CancellationToken ct);
    Task<PricingCalculation> SaveAsync(PricingScenario scenario,string actor,CancellationToken ct);
    Task<PricingCalculation> GetAsync(Guid id,CancellationToken ct);
    Task<PricingPage<PricingCalculation>> ListAsync(int page,int size,CancellationToken ct);
    Task<PricingCalculation> DecideAsync(Guid id,PricingDecisionRequest request,string actor,CancellationToken ct);
    Task<CompetitorOfferView> StoreOfferAsync(CompetitorOffer offer,string actor,CancellationToken ct);
    Task<CompetitorOfferView> GetOfferAsync(Guid id,CancellationToken ct);
    Task<PricingPage<CompetitorOfferView>> OffersAsync(int page,int size,CancellationToken ct);
    Task WithdrawOfferAsync(Guid id,string actor,CancellationToken ct);
    Task<MarketComparison> CompareAsync(MarketComparisonRequest request,CancellationToken ct);
    Task<PricingRecommendation> RecommendAsync(Guid calculationId,int maxAgeDays,CancellationToken ct);
}
