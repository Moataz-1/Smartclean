namespace Smartclean.Domain.Entities.CleanCheck
{
    public class CompanyCustomer : BaseEntity
    {
        public int CompanyId { get; set; }

        public Company Company { get; set; } = null!;

        public required string CustomerUserId { get; set; }

        public AppUser CustomerUser { get; set; } = null!;

        public DateTime CreatedAtUtc { get; set; }
            = DateTime.UtcNow;
        public ICollection<CustomerLocationAccess> LocationAccesses { get; set; } = new List<CustomerLocationAccess>();
    }
}