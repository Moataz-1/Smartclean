using Smartclean.Contracts.Validation;
using Smartclean.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.CleanCheck
{
    public sealed class ContractWriteDTO : IValidatableObject
    {
        [Required]
        [StringLength(50)]
        [TextInput]
        public required string ContractNumber { get; set; }

        [Required]
        public DateOnly? StartDate { get; set; }

        public DateOnly? EndDate { get; set; }

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            if (StartDate.HasValue &&
                EndDate.HasValue &&
                EndDate.Value < StartDate.Value)
            {
                yield return new ValidationResult(
                    "End date cannot be before start date.",
                    new[] { nameof(EndDate) });
            }
        }
    }

    public sealed record ContractDTO(
        int Id,
        int CompanyId,
        string ContractNumber,
        DateOnly StartDate,
        DateOnly? EndDate,
        string Currency,
        ContractStatus Status,
        DateTime CreatedAtUtc
    );

    public sealed record ContractListItemDTO(
        int Id,
        int CompanyId,
        string ContractNumber,
        DateOnly StartDate,
        DateOnly? EndDate,
        string Currency,
        ContractStatus Status,
        int LocationCount
    );

    public sealed class SetContractStatusDTO
    {
        [Required]
        [EnumDataType(typeof(ContractStatus))]
        public ContractStatus? Status { get; set; }
    }
}