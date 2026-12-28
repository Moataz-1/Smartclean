using Smartclean.Domain.Enums;

namespace Smartclean.Domain.Entities.CleanCheck;

public sealed class EmployeeLocationAssignment : BaseEntity
{
    public int CompanyId { get; set; }
    public int LocationId { get; set; }
    public CleaningLocation Location { get; set; } = null!;
    public required string EmployeeUserId { get; set; }
    public AppUser EmployeeUser { get; set; } = null!;
    public EmployeeAssignmentType AssignmentType { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
