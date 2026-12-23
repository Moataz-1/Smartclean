using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public class ApproveUserDTO
    {
        [Required]
        [StringLength(32)]
        public string Role { get; set; } = string.Empty;
    }
}