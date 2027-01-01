using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.AuftragFinder;

public sealed record OpportunityRegion(string Code,string Name,int Priority);
public sealed record OpportunitySource(string Code,string Name,bool Enabled,string Decision,DateTime? ValidUntilUtc);
public sealed record OpportunityCatalog(IReadOnlyList<OpportunityRegion> Regions,IReadOnlyList<OpportunitySource> Sources,
    IReadOnlyList<string> CleaningCpvCodes,IReadOnlyList<string> TargetSectors);

public sealed record OpportunityPolicyRequest(bool Approved,[Range(1,90)] int RetentionDays,
    [Required,StringLength(500)] string TermsReference,bool ConfirmSourceRights);

public sealed record OpportunityCriteriaRequest([Range(1,36)] int MaxContractMonths,
    [Range(typeof(decimal),"0.25","1000")] decimal? MaxWeeklyHours,[Range(1,30)] int MinDeadlineDays,
    [Range(0,int.MaxValue)] int Revision);
public sealed record OpportunityCriteria(int MaxContractMonths,decimal? MaxWeeklyHours,int MinDeadlineDays,int Revision);

public sealed record OpportunityInput(
    Guid RecordKey,
    [Required,StringLength(120)] string ExternalKey,
    [StringLength(120)] string? ProcurementReference,
    [Required,StringLength(250)] string Title,
    [Required,StringLength(200)] string Issuer,
    [Required,StringLength(40)] string RegionCode,
    [Required,StringLength(100)] string City,
    [Required,StringLength(40)] string SectorCode,
    [StringLength(8)] string? CpvCode,
    DateTimeOffset? DeadlineUtc,
    [Range(1,120)] int? ContractMonths,
    [Range(typeof(decimal),"0.25","10000")] decimal? WeeklyHours,
    bool RequirementsKnown,
    [Required,MaxLength(12)] IReadOnlyList<string> Requirements,
    [Range(typeof(decimal),"0.01","1000000000")] decimal? PublishedBudget,
    [StringLength(3)] string? Currency,
    [Required,StringLength(16)] string TaxBasis,
    [Required,StringLength(16)] string BudgetBasis,
    [Required,StringLength(500)] string SourceUrl,
    [Required,StringLength(500)] string SourceReference);

public sealed record OpportunityImportRequest([Required,StringLength(80)] string SourceCode,bool ConfirmSourceRights,
    [Required,MinLength(1),MaxLength(50)] IReadOnlyList<OpportunityInput> Rows);
public sealed record OpportunityImportResult(int Created,int Updated,int Repeated);
public sealed record OpportunityScore(string Version,int Region,int Service,int Duration,int Capacity,int Deadline,int Total,
    string Eligibility,IReadOnlyList<string> Reasons,string Profitability);

public sealed record OpportunityView(long Id,long EvidenceId,string ExternalKey,string? ProcurementReference,
    string Title,string Issuer,string RegionCode,string City,string SectorCode,string? CpvCode,
    DateTime? DeadlineUtc,int? ContractMonths,decimal? WeeklyHours,bool RequirementsKnown,IReadOnlyList<string> Requirements,
    decimal? PublishedBudget,string? Currency,string TaxBasis,string BudgetBasis,string SourceCode,string SourceUrl,
    string SourceReference,DateTime ObservedAtUtc,DateTime ExpiresAtUtc,string Qualification,
    string Status,bool ContactBlocked,int Revision,int CriteriaRevision,OpportunityScore Score);
public sealed record OpportunityPage<T>(int PageNumber,int PageSize,long TotalCount,IReadOnlyList<T> Data);
public sealed record OpportunityQualificationRequest(long EvidenceId,[Range(0,int.MaxValue)] int Revision,
    [Required,StringLength(16)] string Qualification,[Required,StringLength(250)] string Reason);
public sealed record OpportunityStatusRequest(long EvidenceId,[Range(0,int.MaxValue)] int Revision,
    [Required,StringLength(24)] string Status,bool ContactBlocked,[Required,StringLength(250)] string Reason);
public sealed record OpportunityEvent(int Revision,long EvidenceId,string EventType,string Status,string Qualification,
    bool ContactBlocked,string Reason,DateTime CreatedAtUtc);
public sealed record OpportunityAlert(long Id,long OpportunityId,long EvidenceId,string Title,string Type,DateTime CreatedAtUtc,bool Seen);
public sealed record OpportunitySummary(long Total,long Eligible,long Review,long Excluded,long UpcomingDeadlines,long UnreadAlerts);
public sealed record OpportunityDraftRequest(long EvidenceId,[Range(0,int.MaxValue)] int Revision);
public sealed record OpportunityDraftDecisionRequest([Required,StringLength(16)] string Decision);
public sealed record OpportunityDraft(long Id,long OpportunityId,long EvidenceId,int OpportunityRevision,int CriteriaRevision,
    string Text,string Decision,DateTime CreatedAtUtc);
public sealed record OpportunityScheduleRequest(bool Enabled,[Range(0,23)] int Hour);
public sealed record OpportunitySchedule(bool Enabled,int Hour);
public sealed record OpportunityRun(DateOnly Day,string Status,int Processed,DateTime CompletedAtUtc);
public sealed record OpportunityRetentionResult(int OpportunitiesRemoved,int EvidenceRemoved);
public sealed record OpportunityAiRequest(long EvidenceId,Guid IdempotencyKey);
public sealed record OpportunityAiResult(long EvidenceId,string Recommendation,string Summary,IReadOnlyList<string> Reasons);
