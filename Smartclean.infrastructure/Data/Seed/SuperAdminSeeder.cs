using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Smartclean.core.Constants;
using Smartclean.core.Entities;

namespace Smartclean.infrastructure.Data.Seed
{
    public static class SuperAdminSeeder
    {
        public static async Task SeedSuperAdminAsync(
            UserManager<AppUser> userManager,
            IConfiguration configuration,
            AppDbContext context)
        {
            if (!bool.TryParse(
                configuration["SuperAdmin:BootstrapEnabled"],
                out var enabled) || !enabled)
            {
                return;
            }

            var email = configuration["SuperAdmin:Email"];
            var userName = configuration["SuperAdmin:UserName"];
            var password = configuration["SuperAdmin:Password"];

            if (string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(userName))
            {
                throw new InvalidOperationException(
                    "SuperAdmin configuration is missing.");
            }

            var superAdmins = await userManager
                .GetUsersInRoleAsync(AppRoles.SuperAdmin);

            if (superAdmins.Count > 0)
            {
                return;
            }

            var existingEmail = await userManager
                .FindByEmailAsync(email);

            var existingUserName = await userManager
                .FindByNameAsync(userName);

            if (existingEmail != null || existingUserName != null)
            {
                throw new InvalidOperationException(
                    "SuperAdmin account conflicts with an existing user.");
            }

            if (string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException(
                    "SuperAdmin password is missing.");
            }

            await using var transaction = await context.Database
                .BeginTransactionAsync();

            var user = new AppUser
            {
                UserName = userName,
                Email = email,
                Name = "SuperAdmin",
                EmailConfirmed = true,
                IsApproved = true,
                LockoutEnabled = true
            };

            var createResult = await userManager
                .CreateAsync(user, password);

            if (!createResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Failed to create SuperAdmin account.");
            }

            var roleResult = await userManager
                .AddToRoleAsync(user, AppRoles.SuperAdmin);

            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Failed to assign SuperAdmin role.");
            }

            await transaction.CommitAsync();
        }
    }
}