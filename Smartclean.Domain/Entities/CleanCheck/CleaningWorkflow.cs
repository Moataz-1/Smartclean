using Smartclean.Domain.Enums;

namespace Smartclean.Domain.Entities.CleanCheck;

public sealed class CleaningPlan : BaseEntity
{
    public int CompanyId { get; set; }
    public int LocationId { get; set; }
    public CleaningLocation Location { get; set; } = null!;
    public int Version { get; set; }
    public int Revision { get; set; } = 1;
    public int WorkdayMask { get; set; }
    public TimeOnly? Deadline { get; set; }
    public DateOnly? EffectiveFrom { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string? CreatedByUserId { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public string? ApprovedByUserId { get; set; }
    public ICollection<CleaningPlanItem> Items { get; set; } = new List<CleaningPlanItem>();
}

public sealed class CleaningPlanItem : BaseEntity
{
    public int PlanId { get; set; }
    public CleaningPlan Plan { get; set; } = null!;
    public required string Area { get; set; }
    public required string Description { get; set; }
    public CleaningFrequency Frequency { get; set; }
    public int? Day { get; set; }
    public int Position { get; set; }
}

public sealed class CleaningExecution : BaseEntity
{
    public int CompanyId { get; set; }
    public int LocationId { get; set; }
    public int PlanId { get; set; }
    public CleaningPlan Plan { get; set; } = null!;
    public DateOnly WorkDate { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public bool? CompletedOnTime { get; set; }
    public int Revision { get; set; } = 1;
    public ICollection<CleaningExecutionParticipant> Participants { get; set; } = new List<CleaningExecutionParticipant>();
    public ICollection<CleaningExecutionCheck> Checks { get; set; } = new List<CleaningExecutionCheck>();
}

public sealed class CleaningExecutionParticipant : BaseEntity
{
    public int ExecutionId { get; set; }
    public CleaningExecution Execution { get; set; } = null!;
    public string? EmployeeUserId { get; set; }
    public AppUser? EmployeeUser { get; set; }
    public DateTime JoinedAtUtc { get; set; }
    public DateTime? SignedAtUtc { get; set; }
    public DateTime? ExcusedAtUtc { get; set; }
    public string? ExcusedByUserId { get; set; }
    public string? ExcuseReason { get; set; }
}

public sealed class CleaningExecutionCheck : BaseEntity
{
    public int ExecutionId { get; set; }
    public int PlanId { get; set; }
    public CleaningExecution Execution { get; set; } = null!;
    public int PlanItemId { get; set; }
    public CleaningPlanItem PlanItem { get; set; } = null!;
    public int? CheckedByParticipantId { get; set; }
    public CleaningExecutionParticipant? CheckedByParticipant { get; set; }
    public DateTime? CheckedAtUtc { get; set; }
}
