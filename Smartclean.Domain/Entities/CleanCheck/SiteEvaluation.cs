using Smartclean.Domain.Enums;

namespace Smartclean.Domain.Entities.CleanCheck;

public sealed class SiteEvaluation : BaseEntity
{
    public int CompanyId { get; set; }
    public int LocationId { get; set; }
    public CleaningLocation Location { get; set; } = null!;
    public string? CustomerUserId { get; set; }
    public EvaluationKind Kind { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public int Stars { get; set; }
    public int? CleanlinessStars { get; set; }
    public int? ThoroughnessStars { get; set; }
    public int? ChecklistStars { get; set; }
    public string? Comment { get; set; }
    public string? PublicComment { get; set; }
    public ReviewPublication Publication { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public int Revision { get; set; } = 1;
}
