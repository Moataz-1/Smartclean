namespace Smartclean.Domain.Entities.CleanCheck
{
    public class ContractLocationMonth : BaseEntity
    {
        public int ContractId { get; set; }

        public int ContractMonthId { get; set; }

        public ContractMonth ContractMonth { get; set; } = null!;

        public int ContractLocationId { get; set; }

        public ContractLocation ContractLocation { get; set; } = null!;

        public decimal RevenueNet { get; set; }

        public decimal EmployeeCosts { get; set; }

        public decimal EmployerCosts { get; set; }

        public decimal MaterialCosts { get; set; }

        public decimal TransportCosts { get; set; }

        public decimal OtherAllocatedCosts { get; set; }
    }
}