using Smartclean.Contracts.Validation;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.CleanCheck
{
    public sealed class CompanyWriteDTO
    {
        [Required]
        [StringLength(200)]
        [TextInput]
        public required string Name { get; set; }

        [EmailAddress]
        [StringLength(256)]
        [TextInput]
        public string? Email { get; set; }

        [Phone]
        [StringLength(50)]
        [TextInput]
        public string? Phone { get; set; }

        [Required]
        [StringLength(200)]
        [TextInput]
        public required string Street { get; set; }

        [Required]
        [StringLength(20)]
        [TextInput]
        public required string HouseNumber { get; set; }

        [Required]
        [StringLength(10)]
        [TextInput]
        public required string ZipCode { get; set; }

        [Required]
        [StringLength(100)]
        [TextInput]
        public required string City { get; set; }
    }

    public sealed record CompanyDTO(
        int Id,
        string Name,
        string? Email,
        string? Phone,
        string Street,
        string HouseNumber,
        string ZipCode,
        string City,
        bool IsActive,
        DateTime CreatedAtUtc
    );

    public sealed record CompanyListItemDTO(
        int Id,
        string Name,
        string City,
        bool IsActive,
        int CustomerCount
    );

    public sealed class SetCompanyStatusDTO
    {
        [Required]
        public bool? IsActive { get; set; }
    }
}