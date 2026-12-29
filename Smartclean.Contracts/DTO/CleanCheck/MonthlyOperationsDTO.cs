using System.ComponentModel.DataAnnotations;
using Smartclean.Domain.Enums;

namespace Smartclean.Contracts.DTO.CleanCheck;

public sealed class ReportMonthDTO
{
    [Required] public DateOnly? Month { get; set; }
}
public sealed class ReportPreferenceDTO
{
    [Required] public bool? EmailEnabled { get; set; }
}
public sealed record MonthReportSnapshot(string CompanyName, string LocationName, DateOnly Month,
    int Stars, int? CleanlinessStars, int? ThoroughnessStars, int? ChecklistStars, string? Comment, int? PreviousStars,
    int ScheduledDays, int CompletedDays, int Tasks, int Checked, int DeadlineDays, int OnTimeDays,
    IReadOnlyList<ReportComplaintSummary> Complaints, IReadOnlyList<ReportOfficeSummary> OfficeCheck,
    IReadOnlyList<ReportWeeklyScore> WeeklyEvaluations);
public sealed record ReportComplaintSummary(ComplaintCategory Category, string Title, ComplaintStatus Status, bool RequiresVisit,
    bool VisitCompleted, bool ResponseLate, DateTime? ResolvedAtUtc);
public sealed record ReportOfficeSummary(OfficeArea Area, OfficeCondition Condition, string? Observation, string? Recommendation);
public sealed record ReportWeeklyScore(DateOnly PeriodStart,int Stars);
public sealed record ReportHeader(int Id,int CompanyId,int LocationId,DateOnly Month,DateTime CreatedAtUtc);
public sealed record BonusShareDTO(int ParticipantId,DateOnly WorkDate,string? EmployeeUserId,long AmountCents);
public sealed record BonusDetailDTO(int Id,int FinanceId,int ReportId,long MaximumCents,long AwardedCents,
    int QualityBasisPoints,int ScheduledDays,int CompletedDays,DateTime? ApprovedAtUtc,IReadOnlyList<BonusShareDTO> Shares);
