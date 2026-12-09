using System.ComponentModel.DataAnnotations;

namespace Smartclean.core.DTO
{
    public class AssignRoleDTO
    {
        [Required]
        [StringLength(32)]
        public string Role { get; set; } = string.Empty;
    }
}