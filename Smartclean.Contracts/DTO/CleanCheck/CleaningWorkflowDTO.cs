using System.ComponentModel.DataAnnotations;
using Smartclean.Domain.Enums;

namespace Smartclean.Contracts.DTO.CleanCheck;

public sealed record AccessibleLocationDTO(int CompanyId, string CompanyName, int LocationId,
    string LocationName, string Street, string HouseNumber, string ZipCode, string City, decimal? AreaInSquareMeters);

public sealed record LocationWorkerDTO(int AssignmentId, string? EmployeeName, EmployeeAssignmentType AssignmentType,
    DateOnly StartDate, DateOnly? EndDate);

public sealed class CleaningWorkflowPageParams
{
    [Range(1, 10000)] public int PageNumber { get; set; } = 1;
    [Range(1, 50)] public int PageSize { get; set; } = 20;
    public DateOnly? OnDate { get; set; }
}

public sealed class CleaningPlanItemWriteDTO
{
    [Required, StringLength(100)] public string Area { get; set; } = "";
    [Required, StringLength(300)] public string Description { get; set; } = "";
    [Required] public CleaningFrequency? Frequency { get; set; }
    [Range(1, 28)] public int? Day { get; set; }
}

public sealed class CleaningPlanWriteDTO
{
    [Required, MinLength(1), MaxLength(7)] public List<int> Workdays { get; set; } = [];
    public TimeOnly? Deadline { get; set; }
    [Required, MinLength(1), MaxLength(100)] public List<CleaningPlanItemWriteDTO> Items { get; set; } = [];
    [Range(1, int.MaxValue)] public int? BasedOnPlanId { get; set; }
    [Range(1, int.MaxValue)] public int? Revision { get; set; }
}

public sealed class CleaningPlanApprovalDTO
{
    [Required, Range(1, int.MaxValue)] public int? Revision { get; set; }
    [Required] public DateOnly? EffectiveFrom { get; set; }
}

public sealed record CleaningPlanItemDTO(int Id, string Area, string Description, CleaningFrequency Frequency,
    int? Day, int Position);

public sealed record CleaningPlanSummaryDTO(int Id, int Version, int Revision, DateOnly? EffectiveFrom,
    DateTime? ApprovedAtUtc, DateTime CreatedAtUtc);

public sealed record CleaningPlanDTO(int Id, int CompanyId, int LocationId, int Version, int Revision,
    int[] Workdays, TimeOnly? Deadline, DateOnly? EffectiveFrom, DateTime? ApprovedAtUtc,
    DateTime CreatedAtUtc, IReadOnlyList<CleaningPlanItemDTO> Items);

public sealed record DailyCleaningTaskDTO(int PlanItemId, int? CheckId, string Area, string Description, int Position,
    DateTime? CheckedAtUtc, int? CheckedByParticipantId);

public sealed record CleaningParticipantDTO(int Id, string? EmployeeName, DateTime JoinedAtUtc,
    DateTime? SignedAtUtc, bool IsOwnParticipation, DateTime? ExcusedAtUtc = null, string? ExcuseReason = null);

public sealed record DailyCleaningDTO(DateOnly WorkDate, int? PlanId, int? PlanVersion, TimeOnly? Deadline,
    bool ContractActive, bool CanStart, int? ExecutionId, DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc, bool? CompletedOnTime, IReadOnlyList<DailyCleaningTaskDTO> Items,
    IReadOnlyList<CleaningParticipantDTO> Participants);

public sealed class CleaningCheckWriteDTO
{
    [Required] public bool? IsDone { get; set; }
}

public sealed class CleaningSignatureDTO
{
    [Required] public bool? Confirmed { get; set; }
}

public sealed class CleaningExcuseDTO
{
    [Required, StringLength(500, MinimumLength = 1)] public string Reason { get; set; } = "";
}
