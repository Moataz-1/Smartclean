using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.CleanCheck
{
    public sealed class ContractLocationMonthWriteDTO
        : IValidatableObject
    {
        [Required]
        public decimal? RevenueNet { get; set; }

        [Required]
        public decimal? EmployeeCosts { get; set; }

        [Required]
        public decimal? EmployerCosts { get; set; }

        [Required]
        public decimal? MaterialCosts { get; set; }

        [Required]
        public decimal? TransportCosts { get; set; }

        [Required]
        public decimal? OtherAllocatedCosts { get; set; }

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            var amounts = new (string Name, decimal? Amount)[]
            {
                (nameof(RevenueNet), RevenueNet),
                (nameof(EmployeeCosts), EmployeeCosts),
                (nameof(EmployerCosts), EmployerCosts),
                (nameof(MaterialCosts), MaterialCosts),
                (nameof(TransportCosts), TransportCosts),
                (nameof(OtherAllocatedCosts), OtherAllocatedCosts)
            };

            foreach (var item in amounts)
            {
                if (item.Amount is decimal amount &&
                    (amount < 0 ||
                     amount > 999999999999.99m ||
                     decimal.Round(amount, 2) != amount))
                {
                    yield return new ValidationResult(
                        "Betrag muss nichtnegativ sein, im gültigen Bereich liegen und höchstens zwei Dezimalstellen haben.",
                        new[] { item.Name });
                }
            }
        }
    }

    public sealed record ContractLocationMonthDTO(
        int Id,
        int ContractId,
        int ContractMonthId,
        int ContractLocationId,
        int LocationId,
        string LocationName,
        decimal RevenueNet,
        decimal EmployeeCosts,
        decimal EmployerCosts,
        decimal MaterialCosts,
        decimal TransportCosts,
        decimal OtherAllocatedCosts
    )
    {
        public decimal TotalCosts =>
            EmployeeCosts +
            EmployerCosts +
            MaterialCosts +
            TransportCosts +
            OtherAllocatedCosts;

        public decimal ProfitBeforeBonusAndTaxes =>
            RevenueNet - TotalCosts;

        public decimal MaximumBonus =>
            decimal.Floor(Math.Max(0m, ProfitBeforeBonusAndTaxes) * 20m) / 100m;
    }

    public sealed record ContractMonthLocationDTO(
        int ContractLocationId,
        int LocationId,
        string LocationName,
        decimal? SuggestedMonthlyRevenue,
        ContractLocationMonthDTO? Finance
    );
}
