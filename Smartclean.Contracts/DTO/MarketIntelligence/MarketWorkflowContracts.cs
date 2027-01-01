using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.MarketIntelligence;

// Structured, reviewed signals only: no reviewer names, raw reviews or uploaded documents.
public sealed record MarketEvidenceRequest(
    [Range(typeof(long), "1", "9223372036854775807")] long OrganizationId,
    [Range(typeof(long), "1", "9223372036854775807")] long SiteId,
    Guid RecordKey,
    [Required, StringLength(80)] string SourceCode,
    bool ConfirmSourceRights,
    [Required, StringLength(700)] string SourceReference,
    DateTimeOffset ObservedAt);

public sealed record MarketReviewRequest(
    [Required] MarketEvidenceRequest Evidence,
    [Range(1, 4)] int Stars,
    [Required, MinLength(1), MaxLength(7)] IReadOnlyList<string> Categories);

public sealed record MarketOfferRequest(
    [Required] MarketEvidenceRequest Evidence,
    [Required, StringLength(250)] string Service,
    [Range(typeof(decimal), "0.01", "100000000")] decimal? Amount,
    [Required, StringLength(3)] string Currency,
    [Required, StringLength(16)] string TaxBasis,
    [Required, StringLength(16)] string PriceBasis,
    [Required, StringLength(20)] string Interval,
    [Range(typeof(decimal), "0.01", "100000000")] decimal? AreaSquareMeters,
    [Range(1, 120)] int? ContractMonths);

public sealed record MarketLeadAssessmentRequest(
    [Required] MarketEvidenceRequest Evidence,
    [Required, StringLength(16)] string Need,
    [Required, StringLength(16)] string CapacityFit,
    [StringLength(254)] string? PublicBusinessEmail = null,
    [StringLength(60)] string? PublicBusinessPhone = null,
    bool ConfirmBusinessContactRights = false);

public sealed record MarketRecordedEvidence(long Id, bool Repeated);
public sealed record MarketReviewSignal(long EvidenceId, long OrganizationId, long SiteId,
    int Stars, IReadOnlyList<string> Categories, DateTime ObservedAtUtc, string SourceReference, DateTime ExpiresAtUtc);
public sealed record MarketOfferObservation(long EvidenceId, long OrganizationId, long SiteId, string Service,
    decimal? Amount, string Currency, string TaxBasis, string PriceBasis, string Interval,
    decimal? AreaSquareMeters, int? ContractMonths, DateTime ObservedAtUtc, string SourceReference, DateTime ExpiresAtUtc);
public sealed record MarketCategoryCount(string Category, long Count, string Recommendation, IReadOnlyList<long> EvidenceIds);
public sealed record MarketAnalysis(string RegionCode, DateOnly From, DateOnly ToExclusive,
    long ReviewSampleSize, long CompetitorCount, IReadOnlyList<MarketCategoryCount> Categories, DateTime GeneratedAtUtc);
public sealed record MarketOfferComparison(string Service, string Currency, string TaxBasis, string PriceBasis,
    string Interval, decimal? AreaSquareMeters, int? ContractMonths, long SampleSize,
    decimal Minimum, decimal Maximum, decimal Average);
public sealed record MarketLeadStatusRequest([Required, StringLength(24)] string Status,
    [Range(0, int.MaxValue)] int Revision, bool ContactBlocked, [Required, StringLength(250)] string Reason);
public sealed record MarketLeadEvent(int Revision, string Status, bool ContactBlocked, string Reason,
    DateTime CreatedAtUtc);
public sealed record MarketLeadScore(string Version, int Sector, int Geography, int Need, int Capacity, int Freshness,
    int Total, string Priority, long BusinessEvidenceId, long? AssessmentEvidenceId);
public sealed record MarketLead(long Id, long OrganizationId, long SiteId, string Name, string City, string RegionCode,
    string? Website, string Status, bool ContactBlocked, int Revision, MarketLeadScore Score,
    string? PublicBusinessEmail, string? PublicBusinessPhone, string NeedStatus, string CapacityStatus,
    string BusinessReference, string? AssessmentReference);
public sealed record MarketLeadPage(int PageNumber, int PageSize, long TotalSites, long UniqueCompanies,
    IReadOnlyList<MarketLead> Data);
public sealed record MarketReport(string Period, DateOnly From, DateOnly ToExclusive, string RegionCode,
    long VerifiedCompanies, long NewVerifiedCompanies, long OpenLeadCompanies, long HighPriorityCompanies,
    MarketAnalysis Analysis, IReadOnlyList<MarketOfferComparison> Offers, DateTime GeneratedAtUtc);
public sealed record MarketRetentionResult(int EvidenceRemoved, int SitesRemoved, int OrganizationsRemoved);
public sealed record MarketScheduleRequest(bool Enabled, [Range(0, 6)] int Weekday, [Range(0, 23)] int Hour);
public sealed record MarketSchedule(bool Enabled, int Weekday, int Hour);
public sealed record MarketCollectionRun(DateOnly WeekStart, string Status, DateTime CompletedAtUtc, int ProcessedRecords);
