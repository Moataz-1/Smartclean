using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.CleanCheck
{
    public class ContractLocationWriteDTO : IValidatableObject
    {
        [Required]
        public decimal? AgreedMonthlyRevenue { get; set; }

        [Required]
        public DateOnly? StartDate { get; set; }

        public DateOnly? EndDate { get; set; }

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            if (AgreedMonthlyRevenue is decimal revenue &&
                (revenue < 0 ||
                 revenue > 999999999999.99m ||
                 decimal.Round(revenue, 2) != revenue))
            {
                yield return new ValidationResult(
                    "Ungültiger Monatsumsatz.",
                    new[] { nameof(AgreedMonthlyRevenue) });
            }

            if (StartDate.HasValue &&
                EndDate.HasValue &&
                EndDate.Value < StartDate.Value)
            {
                yield return new ValidationResult(
                    "Enddatum darf nicht vor dem Startdatum liegen.",
                    new[] { nameof(EndDate) });
            }
        }
    }

    public sealed class ContractLocationCreateDTO
        : ContractLocationWriteDTO
    {
        [Range(1, int.MaxValue)]
        public int LocationId { get; set; }
    }

    public sealed record ContractLocationDTO(
        int Id,
        int CompanyId,
        int ContractId,
        int LocationId,
        string LocationName,
        decimal AgreedMonthlyRevenue,
        DateOnly StartDate,
        DateOnly? EndDate
    );
}