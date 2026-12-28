namespace Smartclean.Domain.Entities.CleanCheck
{
    public class ContractLocation : BaseEntity
    {
        public int CompanyId { get; set; }

        public int ContractId { get; set; }

        public Contract Contract { get; set; } = null!;

        public int LocationId { get; set; }

        public CleaningLocation Location { get; set; } = null!;

        public decimal AgreedMonthlyRevenue { get; set; }

        public DateOnly StartDate { get; set; }

        public DateOnly? EndDate { get; set; }
        public ICollection<ContractLocationMonth> MonthlyFinances
            { get; set; } = new List<ContractLocationMonth>();
    }
}
