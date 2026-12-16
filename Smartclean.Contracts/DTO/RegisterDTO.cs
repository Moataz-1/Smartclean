using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public record ResetPasswordDTO : LoginDTO
    {
        [Required]
        public required string Token { get; set; }

        [Required]
        [Compare(nameof(Password))]
        public required string ConfirmPassword { get; set; }
    }
    public record LoginDTO
    {
        [Required]
        [EmailAddress]
        public required string Email { get; set; }

        [Required]
        [MinLength(8)]
        public required string Password { get; set; }
    }
    public record RegisterDTO : LoginDTO
    {
        [Required]
        public required string Name { get; set; }

        [Required]
        public required string UserName { get; set; }
    }
    public record ActiveAcountDTO
    {
        [Required]
        [EmailAddress]
        public required string Email { get; set; }

        [Required]
        public required string Token { get; set; }
    }
}

