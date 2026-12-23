using Smartclean.Contracts.Validation;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public class CreateUserDTO
    {
        [Required]
        [EmailAddress]
        [StringLength(256)]
        [TextInput]
        public string Name { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [StringLength(256)]
        [TextInput]
        public string UserName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [StringLength(256)]
        [TextInput]
        public string Email { get; set; } = string.Empty;

        [Required]
        [StringLength(32)]
        public string Role { get; set; } = string.Empty;
    }
}
