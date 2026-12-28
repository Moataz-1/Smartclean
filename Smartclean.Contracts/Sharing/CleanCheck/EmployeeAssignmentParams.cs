using Smartclean.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.Sharing.CleanCheck;

public sealed class EmployeeAssignmentParams
{
    [Range(1, 10000)]
    public int PageNumber { get; set; } = 1;

    [Range(1, 50)]
    public int PageSize { get; set; } = 20;

    // Inclusive business-local date. Null includes historical and future assignments.
    public DateOnly? OnDate { get; set; }

    [EnumDataType(typeof(EmployeeAssignmentType))]
    public EmployeeAssignmentType? AssignmentType { get; set; }
}

public sealed class EmployeeLookupParams
{
    [Range(1, 10000)]
    public int PageNumber { get; set; } = 1;

    [Range(1, 50)]
    public int PageSize { get; set; } = 20;

    [StringLength(100)]
    public string? Search { get; set; }
}
