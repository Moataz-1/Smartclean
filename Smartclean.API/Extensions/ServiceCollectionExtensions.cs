using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using Smartclean.API.BackgroundServices;
using Smartclean.API.Filters;
using Smartclean.API.HealthChecks;
using Smartclean.API.Observability;


namespace Smartclean.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApiServices(
    this IServiceCollection services,
    IWebHostEnvironment environment,
    IConfiguration configuration)
    {
        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(1);
            options.IncludeSubDomains = false;
            options.Preload = false;
        });

        var frontendBaseUrl = configuration["AppSettings:FrontendBaseUrl"];

        if (!Uri.TryCreate(
                frontendBaseUrl, UriKind.Absolute, out var frontendUri)
            || frontendUri.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrWhiteSpace(frontendUri.Host)
            || !string.IsNullOrEmpty(frontendUri.UserInfo))
        {
            throw new InvalidOperationException(
                "A valid HTTPS frontend URL is required.");
        }

        var frontendOrigin = frontendUri.GetLeftPart(UriPartial.Authority);

        services.AddCors(options =>
        {
            options.AddPolicy("CORSPolicy", policy =>
            {
                policy
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials()
                    .WithOrigins(frontendOrigin);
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
        services.AddSingleton<PhysicalFileProvider>(_ =>
        {
            var webRootPath = environment.WebRootPath
                ?? Path.Combine(environment.ContentRootPath, "wwwroot");

            Directory.CreateDirectory(webRootPath);

            return new PhysicalFileProvider(
                Path.GetFullPath(webRootPath));
        });
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.OperationFilter<CsrfOperationFilter>();
        });
        services.AddAutoMapper(_ => { }, AppDomain.CurrentDomain.GetAssemblies());
        services.AddSmartcleanRateLimiting();
        services.AddSmartcleanObservability(configuration);
        services.AddHostedService<EmailBackgroundService>();
        services.AddHostedService<ImageCleanupBackgroundService>();
        services.AddHealthChecks()
        .AddCheck<PostgreSqlHealthCheck>(
        "postgresql",
        tags: new[] { "ready" },
        timeout: TimeSpan.FromSeconds(5))

        .AddCheck<RedisHealthCheck>(
        "redis",
        tags: new[] { "ready" },
        timeout: TimeSpan.FromSeconds(5));
        return services;
    }
}

