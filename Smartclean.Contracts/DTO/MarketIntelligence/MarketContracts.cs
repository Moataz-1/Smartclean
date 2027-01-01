using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.MarketIntelligence;

public sealed record MarketRegion(string Code, string Name, int Priority);
public sealed record MarketSector(string Code, string Name, bool Targeted);
public sealed record MarketSource(string Code, string Name, bool Enabled, string Decision, DateTime? ValidUntilUtc);
public sealed record MarketCatalog(IReadOnlyList<MarketRegion> Regions, IReadOnlyList<MarketSector> Sectors, IReadOnlyList<MarketSource> Sources);

public sealed record MarketPolicyRequest(
    bool Approved,
    [Range(1, 90)] int RetentionDays,
    [Required, StringLength(700, MinimumLength = 1)] string TermsReference,
    bool ConfirmSourceRights,
    bool AllowDerivedAnalysis = false);

public sealed record MarketImportRow(
    Guid OrganizationKey, Guid SiteKey, Guid RecordKey,
    [Required, StringLength(250)] string Name,
    [Required, StringLength(40)] string SectorCode,
    [Required, StringLength(40)] string RegionCode,
    [Required, StringLength(200)] string SiteLabel,
    [Required, StringLength(100)] string City,
    [StringLength(500)] string? Website,
    [StringLength(500)] string? Services,
    [Required, StringLength(700)] string SourceReference);

public sealed record MarketImportRequest(
    [Required, StringLength(80)] string SourceCode,
    bool ConfirmSourceRights,
    [Required, MinLength(1), MaxLength(50)] IReadOnlyList<MarketImportRow> Rows);

public sealed record MarketCsvRequest(
    [Required, StringLength(80)] string SourceCode,
    bool ConfirmSourceRights,
    [Required, StringLength(65536)] string Csv);

public sealed record MarketImportResult(int CreatedRecords, int RepeatedRecords);
public sealed record MarketCompetitor(long Id, string Name, string SectorCode, string? Website,
    string? Services, bool Active, int Revision, int SiteCount, long EvidenceId, string SourceReference, DateTime ExpiresAtUtc);
public sealed record MarketSite(long Id, string Label, string City, string RegionCode, long EvidenceId, string SourceReference, DateTime ExpiresAtUtc);
public sealed record MarketPage<T>(int PageNumber, int PageSize, long TotalCount, IReadOnlyList<T> Data);
public sealed record MarketCompetitorStatus(bool Active, [Range(0, int.MaxValue)] int Revision);
public sealed record MarketAiRequest(Guid IdempotencyKey);
public sealed record MarketAiFinding(string Category, string Observation, string EvidenceKey);
public sealed record MarketAiResult(string Status, MarketAiFinding? Finding);
