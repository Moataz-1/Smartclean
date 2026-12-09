using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Smartclean.core.Entities;
using Smartclean.core.Interfaces;
using Smartclean.core.Services;
using Smartclean.infrastructure.Data;
using Smartclean.infrastructure.Repositories;
using Smartclean.infrastructure.Services;
using StackExchange.Redis;
using System.Security.Claims;
using System.Text;
using Smartclean.core.Constants;

namespace Smartclean.infrastructure
{
    public static class InfrastructureRegistration
    {
        public static IServiceCollection AddInfrastructure(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.AddScoped(typeof(IGenericRepository<>), typeof(GenricRepositry<>));

            services.AddScoped<IAuth, AuthRepository>();
            services.AddScoped<IUserManagementRepository, UserManagementRepository>();
            services.AddScoped<ICustomerBasketRepository, CustomerBasketRepositry>();
            services.AddScoped<IUnitOfWork, UnitOfWork>();

            services.AddScoped<IEmailService, EmailService>();
            services.AddScoped<IEmailReceiverService, GmailReceiverService>();

            services.AddScoped<IGenerateToken, GenerateToken>();

            services.AddSingleton<IConnectionMultiplexer>(i =>
            {
                var config = ConfigurationOptions.Parse(configuration.GetConnectionString("Redis"));
                return ConnectionMultiplexer.Connect(config);
            });
            services.AddSingleton<IImageManagementService, ImageManagementService>();
            services.AddSingleton<IFileProvider>(new PhysicalFileProvider(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")));

            var connectionString = configuration.GetConnectionString("Smartclean")
                ?? throw new InvalidOperationException("Connection string 'Smartclean' was not found.");

            services.AddDbContext<AppDbContext>(options =>
                options.UseNpgsql(connectionString));

            services.AddIdentity<AppUser, IdentityRole>(options =>
            {
                options.SignIn.RequireConfirmedEmail = true;
                options.User.RequireUniqueEmail = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan =
                    TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();


            services.AddAuthentication(op =>
            {
                op.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                op.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            }).AddJwtBearer(op =>
            {
                op.MapInboundClaims = true;
                op.RequireHttpsMetadata = false;
                op.SaveToken = true;
                op.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Token:Secret"])),
                    ValidateIssuer = true,
                    ValidIssuer = configuration["Token:Issuer"],
                    ValidateAudience = false,
                    ClockSkew = TimeSpan.Zero,
                    RoleClaimType = ClaimTypes.Role,
                    NameClaimType = ClaimTypes.Name,
                };
                op.Events = new JwtBearerEvents()
                {
                    OnMessageReceived = context =>
                    {
                        context.Token =
                            context.Request.Cookies["token"];

                        return Task.CompletedTask;
                    },

                    OnTokenValidated = async context =>
                    {
                        // 1. Read user ID from JWT
                        var userId = context.Principal?
                            .FindFirstValue(
                                ClaimTypes.NameIdentifier);

                        if (string.IsNullOrWhiteSpace(userId))
                        {
                            context.Fail("Invalid user ID");
                            return;
                        }

                        // 2. Get UserManager from DI
                        var userManager = context.HttpContext
                            .RequestServices
                            .GetRequiredService<UserManager<AppUser>>();

                        // 3. Check current user in database
                        var user = await userManager
                            .FindByIdAsync(userId);

                        if (user == null ||
                            !user.IsApproved ||
                            !user.EmailConfirmed)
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
                            context.Fail(
                                "Authentication state has changed");

                            return;
                        }

                        // 4. Check password exists
                        if (!await userManager.HasPasswordAsync(user))
                        {
                            context.Fail("Account is not activated");
                            return;
                        }

                        // 5. Read current database roles
                        var currentRoles = await userManager
                            .GetRolesAsync(user);

                        // 6. Read JWT roles
                        var tokenRoles = context.Principal!
                            .FindAll(ClaimTypes.Role)
                            .Select(claim => claim.Value)
                            .ToHashSet(StringComparer.Ordinal);

                        // 7. Compare roles
                        if (currentRoles.Count != 1 ||
                            !currentRoles.Any(role =>
                                role == AppRoles.SuperAdmin ||
                                role == AppRoles.Admin ||
                                role == AppRoles.Employee ||
                                role == AppRoles.Customer) ||
                                !tokenRoles.SetEquals(currentRoles))
                        {
                            context.Fail(
                                "User permissions have changed");

                            return;
                        }
                    }
                };
            });
            return services;
        }
    }
}
