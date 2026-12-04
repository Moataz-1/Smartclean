using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Smartclean.core.DTO
{
    public record ResetPasswordDTO : LoginDTO
    {
        public string Token { get; set; }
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
