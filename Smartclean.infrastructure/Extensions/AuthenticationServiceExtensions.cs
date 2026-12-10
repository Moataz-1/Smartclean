using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.infrastructure.Services;

namespace Smartclean.infrastructure.Extensions;

public static class AuthenticationServiceExtensions
{
    public static IServiceCollection AddAuthenticationServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddIdentity<AppUser, IdentityRole>(options =>
        {
            options.SignIn.RequireConfirmedEmail = true;
            options.User.RequireUniqueEmail = true;
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        })
        .AddEntityFrameworkStores<Data.AppDbContext>()
        .AddDefaultTokenProviders();

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.MapInboundClaims = true;
            options.RequireHttpsMetadata = false;
            options.SaveToken = true;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(configuration["Token:Secret"])),
                ValidateIssuer = true,
                ValidIssuer = configuration["Token:Issuer"],
                ValidateAudience = false,
                ClockSkew = TimeSpan.Zero,
                RoleClaimType = ClaimTypes.Role,
                NameClaimType = ClaimTypes.Name
            };

            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    context.Token = context.Request.Cookies["token"];
                    return Task.CompletedTask;
                },
                OnTokenValidated = ValidateTokenAsync
            };
        });

        return services;
    }

    private static async Task ValidateTokenAsync(TokenValidatedContext context)
    {
        var userId = context.Principal?.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            context.Fail("Invalid user ID");
            return;
        }

        var userManager = context.HttpContext.RequestServices
            .GetRequiredService<UserManager<AppUser>>();

        var user = await userManager.FindByIdAsync(userId);

        if (user == null || !user.IsApproved || !user.EmailConfirmed)
        {
            context.Fail("Account is no longer valid");
            return;
        }

        var tokenAuthVersion = context.Principal?
            .FindFirstValue(GenerateToken.AuthVersionClaim);

        if (string.IsNullOrWhiteSpace(tokenAuthVersion) ||
            string.IsNullOrWhiteSpace(user.SecurityStamp) ||
            !string.Equals(
                tokenAuthVersion,
                GenerateToken.GetAuthVersion(user.SecurityStamp),
                StringComparison.Ordinal))
        {
            context.Fail("Authentication state has changed");
            return;
        }

        if (!await userManager.HasPasswordAsync(user))
        {
            context.Fail("Account is not activated");
            return;
        }

        var currentRoles = await userManager.GetRolesAsync(user);
        var tokenRoles = context.Principal!
            .FindAll(ClaimTypes.Role)
            .Select(claim => claim.Value)
            .ToHashSet(StringComparer.Ordinal);

        if (currentRoles.Count != 1 ||
            !currentRoles.Any(role =>
                role == AppRoles.SuperAdmin ||
                role == AppRoles.Admin ||
                role == AppRoles.Employee ||
                role == AppRoles.Customer) ||
            !tokenRoles.SetEquals(currentRoles))
        {
            context.Fail("User permissions have changed");
        }
    }
}

