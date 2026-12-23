using Smartclean.Contracts.Validation;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public record ResetPasswordDTO : LoginDTO
    {
        [Required]
        [StringLength(4096)]
        public required string Token { get; set; }

        [Required]
        [StringLength(128, MinimumLength = 8)]
        [Compare(nameof(Password))]
        public required string ConfirmPassword { get; set; }
    }

    public record LoginDTO
    {
        [Required]
        [EmailAddress]
        [StringLength(256)]
        [TextInput]
        public required string Email { get; set; }

        [Required]
        [StringLength(128, MinimumLength = 8)]
        public required string Password { get; set; }
    }

    public record RegisterDTO : LoginDTO
    {
        [Required]
        [EmailAddress]
        [StringLength(256)]
        [TextInput]
        public required string Name { get; set; }

        [Required]
        [EmailAddress]
        [StringLength(256)]
        [TextInput]
        public required string UserName { get; set; }
    }

    public record ActiveAcountDTO
    {
        [Required]
        [EmailAddress]
        [StringLength(256)]
        [TextInput]
        public required string Email { get; set; }

        [Required]
        [StringLength(4096)]
        public required string Token { get; set; }
    }
}