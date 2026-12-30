using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Smartclean.API.Observability;
using Smartclean.Application.Interfaces;
using Smartclean.Application.Services;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.infrastructure.Data;
using Smartclean.infrastructure.Repositories;
using Smartclean.infrastructure.Services;
using Smartclean.infrastructure.Services.Tokens;
using StackExchange.Redis;
namespace Smartclean.IntegrationTests.Fixtures;

using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.infrastructure.Repositories.CleanCheck;

[Collection(PostgreSqlIntegrationCollection.Name)]
public abstract class PostgreSqlIntegrationTestBase : IAsyncLifetime
{
    private readonly List<string> _createdUserIds = [];
    private readonly ServiceProvider _services;

    protected PostgreSqlDatabaseFixture Database { get; }
    protected MemoryRedis Redis { get; } = new();
    protected IConnectionMultiplexer RedisConnection { get; }
    protected RecordingEmailService EmailService { get; } = new();
    protected IServiceProvider Services => _services;

    protected PostgreSqlIntegrationTestBase(
    PostgreSqlDatabaseFixture database,
    IConnectionMultiplexer? redisConnection = null,
    IReadOnlyDictionary<string, string?>? additionalSettings = null,
    Func<IConfiguration, IEmailService>? emailServiceFactory = null,
    IInterceptor[]? interceptors = null)
    {
        Database = database;
        RedisConnection = redisConnection ?? Redis.Connection;

        var settings = new Dictionary<string, string?>
        {
            ["Token:Secret"] = "integration-test-signing-key-with-at-least-64-bytes-for-hmac-sha256",
            ["Token:Issuer"] = "https://smartclean.integration.test",
            ["Token:Audience"] = "Smartclean.IntegrationTests",
            ["AppSettings:FrontendBaseUrl"] = "https://frontend.integration.test",
            ["EmailSettings:From"] = "noreply@integration.test"
        };
        if (additionalSettings is not null)
        {
            foreach (var setting in additionalSettings)
            {
                settings[setting.Key] = setting.Value;
            }
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMetrics();
        services.AddSingleton<SmartcleanTelemetry>();
        services.AddDataProtection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IConnectionMultiplexer>(RedisConnection);
        services.AddSingleton<IEmailService>(
            emailServiceFactory?.Invoke(configuration) ?? EmailService);
        services.AddScoped<AppDbContext>(_ =>
            Database.CreateDbContext(
        interceptors ?? Array.Empty<IInterceptor>()));
        services.AddIdentity<AppUser, IdentityRole>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = true;
                options.Tokens.PasswordResetTokenProvider =
                    PasswordResetTokenProvider.ProviderName;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<PasswordResetTokenProvider>(
                PasswordResetTokenProvider.ProviderName);
        services.Configure<PasswordResetTokenProviderOptions>(options =>
        {
            options.Name = "Smartclean.PasswordReset.IntegrationTests";
            options.TokenLifespan = TimeSpan.FromMinutes(30);
        });
        services.AddScoped<IEmailQueueRepository, EmailQueueRepository>();
        services.AddScoped<IGenerateToken, GenerateToken>();
        services.AddScoped<AuthRepository>();
        services.AddScoped<UserManagementRepository>();
        services.AddScoped<ICompanyRepository, CompanyRepository>();
        services.AddScoped<ICleaningLocationRepository, CleaningLocationRepository>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IEvaluationWorkflow, EvaluationWorkflowRepository>();
        services.AddScoped<MonthlyOperationsRepository>();
        services.AddScoped<IReportMailSource>(provider => provider.GetRequiredService<MonthlyOperationsRepository>());
        services.AddScoped<EmailJobProcessor>();
        services.AddScoped<IEmailJobProcessor>(provider =>
            provider.GetRequiredService<EmailJobProcessor>());

        _services = services.BuildServiceProvider(validateScopes: true);
    }

    public virtual async ValueTask InitializeAsync()
    {
        await Database.ResetEmailJobsAsync();

        using var scope = _services.CreateScope();
        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole>>();

        foreach (var role in new[]
                 {
                     AppRoles.SuperAdmin,
                     AppRoles.Admin,
                     AppRoles.Employee,
                     AppRoles.Customer
                 })
        {
            if (await roleManager.RoleExistsAsync(role))
            {
                continue;
            }

            var result = await roleManager.CreateAsync(
                new IdentityRole(role));
            Assert.True(
                result.Succeeded,
                string.Join("; ", result.Errors.Select(error => error.Description)));
        }
    }

    public async ValueTask DisposeAsync()
    {
        using var scope = _services.CreateScope();
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<AppUser>>();

        foreach (var userId in _createdUserIds)
        {
            var user = await userManager.FindByIdAsync(userId);
            if (user is not null)
            {
                var result = await userManager.DeleteAsync(user);
                Assert.True(
                    result.Succeeded,
                    string.Join("; ", result.Errors.Select(error => error.Description)));
            }
        }

        await Database.ResetEmailJobsAsync();
        await _services.DisposeAsync();
    }

    protected async Task<AppUser> CreateUserAsync(
        string? role = null,
        bool emailConfirmed = true,
        bool isApproved = true,
        bool withPassword = true,
        string? userId = null)
    {
        using var scope = _services.CreateScope();
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<AppUser>>();
        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole>>();
        var suffix = Guid.NewGuid().ToString("N");
        var user = new AppUser
        {
            Name = "Integration User",
            UserName = $"integration-{suffix}",
            Email = $"integration-{suffix}@example.invalid",
            EmailConfirmed = emailConfirmed,
            IsApproved = isApproved,
            LockoutEnabled = true
        };
        if (userId is not null)
        {
            user.Id = userId;
        }

        var createResult = withPassword
            ? await userManager.CreateAsync(user, "Test!Password-123")
            : await userManager.CreateAsync(user);
        Assert.True(
            createResult.Succeeded,
            string.Join("; ", createResult.Errors.Select(error => error.Description)));
        _createdUserIds.Add(user.Id);

        if (role is not null)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var roleResult = await roleManager.CreateAsync(
                    new IdentityRole(role));
                Assert.True(
                    roleResult.Succeeded,
                    string.Join("; ", roleResult.Errors.Select(error => error.Description)));
            }

            var addRoleResult = await userManager.AddToRoleAsync(user, role);
            Assert.True(
                addRoleResult.Succeeded,
                string.Join("; ", addRoleResult.Errors.Select(error => error.Description)));
        }

        return user;
    }

    protected void TrackUser(string userId) => _createdUserIds.Add(userId);

    protected IServiceScope CreateScope() => _services.CreateScope();
}
