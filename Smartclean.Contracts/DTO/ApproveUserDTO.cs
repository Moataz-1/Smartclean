using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public class ApproveUserDTO
    {
        [Required]
        public string Role { get; set; } = string.Empty;
    }
}
