using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.CleanCheck
{
    public sealed class GrantCustomerLocationAccessDTO
    {
        [Range(1, int.MaxValue)]
        public int CompanyCustomerId { get; set; }
    }

    public sealed record CustomerLocationAccessDTO(
        int Id,
        int CompanyCustomerId,
        string CustomerUserId,
        string? Name,
        string? Email,
        DateTime GrantedAtUtc
    );
}