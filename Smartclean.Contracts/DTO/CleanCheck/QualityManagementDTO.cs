using System.ComponentModel.DataAnnotations;
using Smartclean.Domain.Enums;

namespace Smartclean.Contracts.DTO.CleanCheck;

public sealed class ComplaintCreateDTO
{
    [Required] public ComplaintCategory? Category { get; set; }
    [Required, StringLength(200)] public string Title { get; set; } = "";
    [Required, StringLength(2000)] public string Description { get; set; } = "";
    [Range(1, int.MaxValue)] public int? ExecutionId { get; set; }
    public bool Urgent { get; set; }
}
public sealed class ComplaintUpdateDTO
{
    [Range(1, int.MaxValue)] public int Revision { get; set; }
    [Required] public ComplaintStatus? Status { get; set; }
    [StringLength(1000)] public string? Note { get; set; }
}
public sealed class ComplaintAssignmentDTO
{
    [Range(1, int.MaxValue)] public int Revision { get; set; }
    [StringLength(450)] public string? EmployeeUserId { get; set; }
}
public sealed class ComplaintVisitDTO
{
    [Range(1, int.MaxValue)] public int Revision { get; set; }
    [Required, StringLength(1000)] public string Note { get; set; } = "";
}
public sealed class ComplaintPageParams
{
    [Range(1, 10000)] public int PageNumber { get; set; } = 1;
    [Range(1, 50)] public int PageSize { get; set; } = 20;
    public ComplaintStatus? Status { get; set; }
    public bool NeedsAttention { get; set; }
}
public sealed record ComplaintDTO(int Id, int CompanyId, int LocationId, int? ExecutionId, ComplaintCategory Category, string Title,
    string Description, ComplaintStatus Status, DateTime CreatedAtUtc, DateTime ResponseDueAtUtc,
    DateTime? FirstResponseAtUtc, DateTime? ResolvedAtUtc, DateTime? ClosedAtUtc, bool ResponseLate,
    bool RequiresVisit, DateTime? VisitCompletedAtUtc, int Revision, bool Assigned, string? AssignedEmployeeUserId);
public sealed record ComplaintEventDTO(ComplaintStatus Status, string? Note, DateTime CreatedAtUtc, int Revision);
public sealed class OfficeInspectionWriteDTO
{
    [Required, MinLength(6), MaxLength(6)] public List<OfficeInspectionItemWriteDTO> Items { get; set; } = [];
}
public sealed class OfficeInspectionItemWriteDTO
{
    [Required] public OfficeArea? Area { get; set; }
    [Required] public OfficeCondition? Condition { get; set; }
    [StringLength(1000)] public string? Observation { get; set; }
    [StringLength(1000)] public string? Recommendation { get; set; }
}
public sealed record OfficeInspectionDTO(int Id, DateOnly Month, DateTime InspectedAtUtc, IReadOnlyList<OfficeInspectionItemDTO> Items);
public sealed record OfficeInspectionItemDTO(int Id, OfficeArea Area, OfficeCondition Condition, string? Observation, string? Recommendation, bool HasPhoto);
public sealed class OfficePhotoDTO
{
    [Required, StringLength(1400000)] public string Base64Image { get; set; } = "";
}
