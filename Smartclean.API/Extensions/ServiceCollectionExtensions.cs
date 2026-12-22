using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using Smartclean.API.BackgroundServices;
using Smartclean.API.Filters;


namespace Smartclean.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApiServices(
        this IServiceCollection services,
        IWebHostEnvironment environment)
    {
        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(1);
            options.IncludeSubDomains = false;
            options.Preload = false;
        });

        services.AddCors(options =>
        {
            options.AddPolicy("CORSPolicy", policy =>
            {
                policy
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials()
                    .WithOrigins("https://localhost:4200");
            });
        });

        services.AddMemoryCache();
        services.AddControllersWithViews(options =>
        {
            options.Filters.Add(
                new AutoValidateAntiforgeryTokenAttribute());
        });
        services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-TOKEN";

            options.Cookie.Name =
                "__Host-Smartclean.Antiforgery";

            options.Cookie.HttpOnly = true;

            options.Cookie.SecurePolicy =
                CookieSecurePolicy.Always;

            options.Cookie.SameSite =
                SameSiteMode.Strict;

            options.Cookie.Path = "/";
        });
        services.AddAuthorizationBuilder()
                .SetFallbackPolicy(
        new AuthorizationPolicyBuilder(
            JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .Build());
        services.AddSingleton<IFileProvider>(environment.WebRootFileProvider);
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.OperationFilter<CsrfOperationFilter>();
        });
        services.AddAutoMapper(_ => { }, AppDomain.CurrentDomain.GetAssemblies());
        services.AddSmartcleanRateLimiting();
        services.AddHostedService<EmailBackgroundService>();
        services.AddHostedService<ImageCleanupBackgroundService>();
        return services;
    }
}

