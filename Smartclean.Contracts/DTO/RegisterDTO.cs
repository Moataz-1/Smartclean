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
        public string Email { get; set; }

        [Required]
        [MinLength(8)]
        public string Password { get; set; }
    }
    public record RegisterDTO : LoginDTO
    {
        [Required]
        public string Name { get; set; }

        [Required]
        public string UserName { get; set; }
    }
    public record ActiveAcountDTO
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; }

        [Required]
        public string Token { get; set; }
    }
}

