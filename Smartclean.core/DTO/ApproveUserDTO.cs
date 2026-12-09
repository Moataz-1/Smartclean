using System.ComponentModel.DataAnnotations;

namespace Smartclean.core.DTO
{
    public class ApproveUserDTO
    {
        [Required]
        public string Role { get; set; } = string.Empty;
    }
}