using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public class ForgotPasswordDTO
    {
        [Required]
        [EmailAddress]
        public required string Email { get; set; }
    }
}