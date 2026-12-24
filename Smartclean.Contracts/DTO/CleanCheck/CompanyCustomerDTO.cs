using Smartclean.Contracts.Validation;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.CleanCheck
{
    public sealed class LinkCompanyCustomerDTO
    {
        [Required]
        [StringLength(128)]
        [TextInput]
        public required string CustomerUserId { get; set; }
    }

    public sealed record CompanyCustomerDTO(
        int Id,
        string CustomerUserId,
        string? Name,
        string? Email,
        DateTime CreatedAtUtc
    );
}