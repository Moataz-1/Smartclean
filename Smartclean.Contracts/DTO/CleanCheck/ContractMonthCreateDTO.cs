using Smartclean.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.CleanCheck
{
    public sealed class ContractMonthCreateDTO : IValidatableObject
    {
        [Required]
        public DateOnly? Month { get; set; }

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            if (Month.HasValue && Month.Value.Day != 1)
            {
                yield return new ValidationResult(
                    "Das Datum muss der erste Tag eines Monats sein.",
                    new[] { nameof(Month) });
            }
        }
    }

    public sealed record ContractMonthDTO(
        int Id,
        int ContractId,
        DateOnly Month,
        ContractMonthStatus Status,
        DateTime? ClosedAtUtc,
        string? ClosedByUserId,
        int LocationCount,
        decimal RevenueNet,
        decimal TotalCosts,
        int RecordedLocationCount,
        decimal MaximumBonus
    )
    {
        public decimal ProfitBeforeBonusAndTaxes =>
            RevenueNet - TotalCosts;

        public int MissingLocationCount => Math.Max(0, LocationCount - RecordedLocationCount);
    }
    public sealed record ContractFinancePageDTO<T>(
        int PageNumber,
        int PageSize,
        int TotalCount,
        IReadOnlyList<T> Data
    );
}
