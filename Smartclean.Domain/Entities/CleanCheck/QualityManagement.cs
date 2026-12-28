using Smartclean.Domain.Enums;

namespace Smartclean.Domain.Entities.CleanCheck;

public sealed class CleaningComplaint : BaseEntity
{
    public int CompanyId { get; set; }
    public int LocationId { get; set; }
    public CleaningLocation Location { get; set; } = null!;
    public int? ExecutionId { get; set; }
    public CleaningExecution? Execution { get; set; }
    public string? CustomerUserId { get; set; }
    public string? AssignedEmployeeUserId { get; set; }
    public ComplaintCategory Category { get; set; }
    public required string Title { get; set; }
    public required string IssueKey { get; set; }
    public required string Description { get; set; }
    public ComplaintStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ResponseDueAtUtc { get; set; }
    public DateTime? FirstResponseAtUtc { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    public bool RequiresVisit { get; set; }
    public DateTime? VisitCompletedAtUtc { get; set; }
    public int Revision { get; set; } = 1;
    public ICollection<ComplaintEvent> Events { get; set; } = new List<ComplaintEvent>();
}

public sealed class ComplaintEvent : BaseEntity
{
    public int ComplaintId { get; set; }
    public CleaningComplaint Complaint { get; set; } = null!;
    public ComplaintStatus Status { get; set; }
    public string? ActorUserId { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int Revision { get; set; }
}

public sealed class OfficeInspection : BaseEntity
{
    public int CompanyId { get; set; }
    public int LocationId { get; set; }
    public CleaningLocation Location { get; set; } = null!;
    public DateOnly Month { get; set; }
    public DateTime InspectedAtUtc { get; set; }
    public string? InspectorUserId { get; set; }
    public ICollection<OfficeInspectionItem> Items { get; set; } = new List<OfficeInspectionItem>();
}

public sealed class OfficeInspectionItem : BaseEntity
{
    public int InspectionId { get; set; }
    public OfficeInspection Inspection { get; set; } = null!;
    public OfficeArea Area { get; set; }
    public OfficeCondition Condition { get; set; }
    public string? Observation { get; set; }
    public string? Recommendation { get; set; }
    public OfficeInspectionPhoto? Photo { get; set; }
}

public sealed class OfficeInspectionPhoto : BaseEntity
{
    public int ItemId { get; set; }
    public OfficeInspectionItem Item { get; set; } = null!;
    public required byte[] Jpeg { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
