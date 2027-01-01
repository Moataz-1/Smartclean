namespace Smartclean.Contracts.DTO.PricingAgent;

// Null means not configured, never zero or free.
public sealed record PricingProfileRequest(int Revision, decimal? GrossHourlyWage, decimal? EmployerCostPercent,
    decimal? ProductiveTimePercent, decimal? ReservePercent, decimal? MinimumMarginPercent, decimal? TargetMarginPercent,
    decimal? IntroductionHourlyNet, decimal? StandardHourlyNet, DateOnly? WageVerifiedOn, string? WageEvidenceReference);
public sealed record PricingProfile(int Revision, decimal? GrossHourlyWage, decimal? EmployerCostPercent,
    decimal? ProductiveTimePercent, decimal? ReservePercent, decimal? MinimumMarginPercent, decimal? TargetMarginPercent,
    decimal? IntroductionHourlyNet, decimal? StandardHourlyNet, DateOnly? WageVerifiedOn, string? WageEvidenceReference);
public sealed record PricingTask(string Code, string Label, string Unit, bool IsExtra, decimal QuantityPerVisit,
    decimal VisitsPerMonth, decimal? MinutesPerUnit, decimal? DirectCostNetPerUnit, decimal? ExtraPriceNetPerUnit);
public sealed record PricingScenario(Guid RecordKey, int ProfileRevision, string Title, string RateMode, decimal? ManualHourlyNet,
    string ScopeKey, string Region, string Service, bool MaterialsIncluded, bool TravelIncluded,
    decimal? MonthlyTravelCost, decimal? MonthlyEquipmentCost, decimal? MonthlyAdministrationCost,
    decimal? MonthlyOtherCost, bool InputsConfirmed, IReadOnlyList<PricingTask> Tasks);
public sealed record PricingLine(string Code, string Label, string Unit, bool IsExtra, decimal MonthlyQuantity, decimal PersonHours,
    decimal? LaborCost, decimal? DirectCost, decimal? AllocatedSharedAndReserve, decimal? TotalCost,
    decimal? BreakEvenPrice, decimal? MinimumPrice, decimal? ProposedPrice, decimal? Contribution);
public sealed record PricingResult(string CalculationVersion, int ProfileRevision, string State, IReadOnlyList<string> MissingFields,
    IReadOnlyList<string> Warnings, decimal BasePersonHours, decimal ExtraPersonHours, decimal? EffectiveLaborHourly,
    decimal? TotalCostNet, decimal? BreakEvenNet, decimal? MinimumNet, decimal? TargetNet, decimal? ProposedNet,
    decimal? ContributionNet, decimal? MarginPercent, decimal? BaseHourlyNet, IReadOnlyList<PricingLine> Lines);
public sealed record PricingCalculation(Guid Id, PricingScenario Scenario, PricingResult Result, string Decision,
    DateTime CreatedAtUtc, DateTime? DecidedAtUtc,string? DecisionReason);
public sealed record PricingDecisionRequest(string Decision, string Reason);
public sealed record PricingPage<T>(int PageNumber,int PageSize,long TotalCount,IReadOnlyList<T> Data);

public sealed record CompetitorExtra(string Label,string Unit,decimal Amount,string TaxBasis,decimal? VatPercent);
public sealed record CompetitorIssue(string Category,string EvidenceReference,DateOnly ObservedOn);
public sealed record CompetitorOffer(Guid RecordKey, string CompanyKey, string CompanyName, string Region, string Service,
    string ScopeKey, string SourceReference, DateOnly ObservedOn, DateOnly? ValidUntil,
    string Currency, string Basis, decimal Amount, string TaxBasis, decimal? VatPercent, decimal? MonthlyPersonHours,
    decimal? MonthlyVisits, decimal? MonthlyUnits, decimal? MinimumHoursPerVisit,
    bool? MaterialsIncluded, bool? TravelIncluded, decimal? ExtraTravelNetPerVisit, decimal? ExtraMaterialsNetPerMonth,
    decimal? RatingStars, int? RatingCount, DateOnly? RatingObservedOn, string? RatingSourceReference,
    IReadOnlyList<CompetitorExtra> Extras, IReadOnlyList<CompetitorIssue> Issues);
public sealed record CompetitorOfferView(CompetitorOffer Offer, bool Withdrawn, DateTime CreatedAtUtc);
public sealed record MarketComparisonRequest(string Region,string Service,string ScopeKey,bool MaterialsIncluded,
    bool TravelIncluded,int MaxAgeDays);
public sealed record ComparedOffer(Guid RecordKey,string CompanyName,DateOnly ObservedOn,decimal? EffectiveHourlyNet,
    decimal? MonthlyNet,decimal? ExtraTravelNetPerVisit,decimal? ExtraMaterialsNetPerMonth,decimal? RatingStars,int? RatingCount,DateOnly? RatingObservedOn,string? RatingSourceReference,
    IReadOnlyList<CompetitorExtra> Extras,IReadOnlyList<CompetitorIssue> Issues,string? ExclusionReason);
public sealed record MarketComparison(string Version, DateOnly AsOf,int ComparableCompanies,int MinimumSampleSize,
    decimal? MinimumHourlyNet,decimal? MedianHourlyNet,decimal? MaximumHourlyNet,
    IReadOnlyList<ComparedOffer> Offers,IReadOnlyList<string> Warnings);
public sealed record PricingRecommendation(Guid CalculationId, int ProfileRevision, decimal? ProposedNet,
    decimal? MinimumNet,decimal? BaseHourlyNet,decimal? MarketMedianHourlyNet,decimal? DifferenceHourlyNet,
    string Recommendation,IReadOnlyList<string> Reasons);
