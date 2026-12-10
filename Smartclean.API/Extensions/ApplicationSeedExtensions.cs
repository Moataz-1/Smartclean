using Microsoft.AspNetCore.Identity;
using Smartclean.Domain.Entities;
using Smartclean.infrastructure.Data;
using Smartclean.infrastructure.Data.Seed;

namespace Smartclean.API.Extensions;

public static class ApplicationSeedExtensions
{
    public static async Task SeedApplicationDataAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();

        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole>>();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<AppUser>>();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        await RoleSeeder.SeedRolesAsync(roleManager);
        await SuperAdminSeeder.SeedSuperAdminAsync(
            userManager,
            app.Configuration,
            dbContext);
    }
}

