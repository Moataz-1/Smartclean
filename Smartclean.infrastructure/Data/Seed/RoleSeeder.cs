using Microsoft.AspNetCore.Identity;
using Smartclean.Domain.Constants;

namespace Smartclean.infrastructure.Data.Seed
{
    public static class RoleSeeder
    {
        public static async Task SeedRolesAsync(
            RoleManager<IdentityRole> roleManager)
        {
            string[] roles =
            {
                AppRoles.SuperAdmin,
                AppRoles.Admin,
                AppRoles.Employee,
                AppRoles.Customer
            };

            foreach (var role in roles)
            {
                if (!await roleManager.RoleExistsAsync(role))
                {
                    var result = await roleManager.CreateAsync(
                        new IdentityRole(role)
                    );

                    if (!result.Succeeded)
                    {
                        throw new InvalidOperationException(
                            $"Failed to create role: {role}"
                        );
                    }
                }
            }
        }
    }
}
