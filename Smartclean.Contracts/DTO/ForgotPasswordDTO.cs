using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public class ForgotPasswordDTO
    {
        [Required]
        [EmailAddress]
        [StringLength(256)]
        public required string Email { get; set; }
    }
}