using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.infrastructure.Services;
using Smartclean.infrastructure.Services.Tokens;
using System.Security.Claims;
using System.Text;

namespace Smartclean.infrastructure.Extensions;

public static class AuthenticationServiceExtensions
{
    public static IServiceCollection AddAuthenticationServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var jwtSecret = configuration["Token:Secret"];
        var jwtIssuer = configuration["Token:Issuer"];
        var jwtAudience = configuration["Token:Audience"];

        if (string.IsNullOrWhiteSpace(jwtSecret) ||
            Encoding.UTF8.GetByteCount(jwtSecret) < 32)
        {
            throw new InvalidOperationException(
                "JWT Secret must contain at least 32 bytes.");
        }

        if (string.IsNullOrWhiteSpace(jwtIssuer))
        {
            throw new InvalidOperationException(
                "JWT Issuer is missing.");
        }

        if (string.IsNullOrWhiteSpace(jwtAudience))
        {
            throw new InvalidOperationException(
                "JWT Audience is missing.");
        }

        var signingKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(jwtSecret));
        services.AddIdentity<AppUser, IdentityRole>(options =>
        {
            options.SignIn.RequireConfirmedEmail = true;
            options.User.RequireUniqueEmail = true;

            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;

            options.Lockout.DefaultLockoutTimeSpan =
                TimeSpan.FromMinutes(15);

            options.Tokens.PasswordResetTokenProvider =
                PasswordResetTokenProvider.ProviderName;
        })
        .AddEntityFrameworkStores<Data.AppDbContext>()
        .AddDefaultTokenProviders()
        .AddTokenProvider<PasswordResetTokenProvider>(
        PasswordResetTokenProvider.ProviderName);

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.MapInboundClaims = true;

            options.RequireHttpsMetadata = true;
            options.SaveToken = false;
            options.IncludeErrorDetails = false;

            options.TokenValidationParameters =
                new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = signingKey,

                    ValidateIssuer = true,
                    ValidIssuer = jwtIssuer,

                    ValidateAudience = true,
                    ValidAudience = jwtAudience,

                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,

                    ValidAlgorithms = new[]
                    {
                        SecurityAlgorithms.HmacSha256
                    },

                    ClockSkew = TimeSpan.Zero,

                    RoleClaimType = ClaimTypes.Role,
                    NameClaimType = ClaimTypes.Name
                };

            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    context.Token = context.Request.Cookies[
                        AuthenticationConstants.CookieName];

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

