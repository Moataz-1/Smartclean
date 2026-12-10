using Microsoft.AspNetCore.Identity;

namespace Smartclean.Domain.Entities
{
    public class AppUser : IdentityUser
    {
        public string? Name { get; set; }
        public Address? Address { get; set; }
        public bool IsApproved { get; set; } = false;
    }
}

