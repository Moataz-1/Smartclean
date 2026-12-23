using Smartclean.Contracts.Validation;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public class AcceptInvitationDTO
    {
        [Required]
        [EmailAddress]
        [StringLength(450)]
        [TextInput]
        public string UserId { get; set; } = string.Empty;

        [Required]
        [StringLength(4096)]
        public string Token { get; set; } = string.Empty;

        [Required]
        [StringLength(128, MinimumLength = 8)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [StringLength(128, MinimumLength = 8)]
        [Compare(nameof(Password))]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
