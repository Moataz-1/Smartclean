namespace Smartclean.Domain.Entities.CleanCheck
{
    public class Company : BaseEntity
    {
        public required string Name { get; set; }

        public string? Email { get; set; }

        public string? Phone { get; set; }

        public required string Street { get; set; }

        public required string HouseNumber { get; set; }

        public required string ZipCode { get; set; }

        public required string City { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAtUtc { get; set; }
            = DateTime.UtcNow;

        public ICollection<CompanyCustomer> Customers { get; set; }
            = new List<CompanyCustomer>();

        public ICollection<CleaningLocation> Locations { get; set; }
            = new List<CleaningLocation>();
    }
}