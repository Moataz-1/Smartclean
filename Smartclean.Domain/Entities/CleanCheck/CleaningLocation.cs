namespace Smartclean.Domain.Entities.CleanCheck
{
    public class CleaningLocation : BaseEntity
    {
        public int CompanyId { get; set; }

        public Company Company { get; set; } = null!;

        public required string Name { get; set; }

        public required string Street { get; set; }

        public required string HouseNumber { get; set; }

        public required string ZipCode { get; set; }

        public required string City { get; set; }

        public decimal? AreaInSquareMeters { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAtUtc { get; set; }
            = DateTime.UtcNow;

        public ICollection<CustomerLocationAccess> CustomerAccesses
        { get; set; } = new List<CustomerLocationAccess>();
    }
}