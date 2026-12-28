using System.ComponentModel.DataAnnotations;
using Smartclean.Domain.Enums;

namespace Smartclean.Contracts.DTO.CleanCheck;

public sealed class EvaluationPageParams
{
    [Range(1, 10000)] public int PageNumber { get; set; } = 1;
    [Range(1, 50)] public int PageSize { get; set; } = 20;
}

public sealed class EvaluationScheduleParams
{
    [Range(1, 10000)] public int PageNumber { get; set; } = 1;
    [Range(1, 50)] public int PageSize { get; set; } = 20;
    public EvaluationKind Kind { get; set; } = EvaluationKind.Monthly;
    public DateOnly? PeriodStart { get; set; }
}

public sealed class EvaluationWriteDTO
{
    [Required] public EvaluationKind? Kind { get; set; }
    [Required] public DateOnly? PeriodStart { get; set; }
    [Range(1, 5)] public int Stars { get; set; }
    [Range(1, 5)] public int? CleanlinessStars { get; set; }
    [Range(1, 5)] public int? ThoroughnessStars { get; set; }
    [Range(1, 5)] public int? ChecklistStars { get; set; }
    [StringLength(2000)] public string? Comment { get; set; }
    public bool ConsentToPublish { get; set; }
    [StringLength(1000)] public string? PublicComment { get; set; }
}

public sealed class EvaluationPublicationDTO
{
    [Range(1, int.MaxValue)] public int Revision { get; set; }
    [Required] public bool? Publish { get; set; }
}

public sealed record EvaluationDTO(int Id, EvaluationKind Kind, DateOnly PeriodStart, DateOnly PeriodEnd,
    int Stars, int? CleanlinessStars, int? ThoroughnessStars, int? ChecklistStars, string? Comment,
    DateTime SubmittedAtUtc, ReviewPublication Publication, string? PublicComment, int Revision);

public sealed record EmployeeEvaluationDTO(int Id, EvaluationKind Kind, DateOnly PeriodStart, DateOnly PeriodEnd,
    int Stars, int? CleanlinessStars, int? ThoroughnessStars, int? ChecklistStars, string? Comment);

public sealed record EvaluationScheduleDTO(int CompanyId, string CompanyName, int LocationId, string LocationName,
    EvaluationKind Kind, DateOnly PeriodStart, DateOnly PeriodEnd, DateOnly OpensOn, DateOnly DueOn,
    bool Required, bool HasEvaluation, bool CanSubmit, bool Overdue, int? EvaluationId);

public sealed record PublicReviewDTO(DateOnly Month, int Stars, string? Comment);
