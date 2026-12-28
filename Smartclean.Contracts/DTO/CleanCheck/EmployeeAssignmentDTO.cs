using Smartclean.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.CleanCheck;

public sealed class EmployeeAssignmentCreateDTO : IValidatableObject
{
    [Required, StringLength(450)]
    public required string EmployeeUserId { get; set; }

    [Required, EnumDataType(typeof(EmployeeAssignmentType))]
    public EmployeeAssignmentType? AssignmentType { get; set; }

    [Required]
    public DateOnly? StartDate { get; set; }

    public DateOnly? EndDate { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartDate.HasValue && EndDate.HasValue && EndDate.Value < StartDate.Value)
            yield return new ValidationResult("Das Enddatum darf nicht vor dem Startdatum liegen.",
                new[] { nameof(EndDate) });
    }
}

public sealed class EndEmployeeAssignmentDTO
{
    [Required]
    public DateOnly? EndDate { get; set; }
}

public sealed record EmployeeAssignmentDTO(
    int Id, int CompanyId, string CompanyName, int LocationId, string LocationName,
    string EmployeeUserId, string? EmployeeName, EmployeeAssignmentType AssignmentType,
    DateOnly StartDate, DateOnly? EndDate, DateTime CreatedAtUtc);

public sealed record EmployeeLookupDTO(string EmployeeUserId, string? Name, string? Email);
