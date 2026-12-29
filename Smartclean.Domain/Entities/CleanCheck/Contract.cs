using Smartclean.Domain.Enums;

namespace Smartclean.Domain.Entities.CleanCheck
{
    public class Contract : BaseEntity
    {
        public int CompanyId { get; set; }

        public Company Company { get; set; } = null!;

        public required string ContractNumber { get; set; }

        public DateOnly StartDate { get; set; }

        public DateOnly? EndDate { get; set; }

        // Last day actually covered; null for an unactivated cancellation.
        public DateOnly? ActualEndDate { get; set; }

        public string Currency { get; set; } = "EUR";

        public ContractStatus Status { get; set; }
            = ContractStatus.Draft;

        public DateTime CreatedAtUtc { get; set; }
            = DateTime.UtcNow;

        public ICollection<ContractLocation> ContractLocations
        { get; set; } = new List<ContractLocation>();

        public ICollection<ContractMonth> Months { get; set; }
            = new List<ContractMonth>();
    }
}