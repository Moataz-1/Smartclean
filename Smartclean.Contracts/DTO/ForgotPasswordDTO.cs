using Smartclean.Contracts.Validation;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public class ForgotPasswordDTO
    {
        [Required]
        [EmailAddress]
        [StringLength(256)]
        [TextInput]
        public required string Email { get; set; }
    }
}