using Microsoft.AspNetCore.Identity;

namespace Smartclean.core.Entities
{
    public class AppUser : IdentityUser
    {
        public string? Name { get; set; }
        public Address? Address { get; set; }
    }
}
