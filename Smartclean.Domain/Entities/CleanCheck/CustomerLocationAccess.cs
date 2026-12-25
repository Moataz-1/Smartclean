namespace Smartclean.Domain.Entities.CleanCheck
{
    public class CustomerLocationAccess : BaseEntity
    {
        public int CompanyId { get; set; }

        public int CompanyCustomerId { get; set; }

        public CompanyCustomer CompanyCustomer { get; set; }
            = null!;

        public int LocationId { get; set; }

        public CleaningLocation Location { get; set; }
            = null!;

        public DateTime GrantedAtUtc { get; set; }
            = DateTime.UtcNow;
    }
}