using Smartclean.Domain.Enums;

namespace Smartclean.Domain.Entities.CleanCheck
{
    public class ContractMonth : BaseEntity
    {
        public int ContractId { get; set; }

        public Contract Contract { get; set; } = null!;

        public DateOnly Month { get; set; }

        public ContractMonthStatus Status { get; set; }
            = ContractMonthStatus.Open;

        public DateTime? ClosedAtUtc { get; set; }

        public string? ClosedByUserId { get; set; }

        public AppUser? ClosedByUser { get; set; }

        public ICollection<ContractLocationMonth> LocationMonths
        { get; set; } = new List<ContractLocationMonth>();
    }
}