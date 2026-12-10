using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Smartclean.infrastructure.Data;
using StackExchange.Redis;

namespace Smartclean.infrastructure.Extensions;

public static class DataServiceExtensions
{
    public static IServiceCollection AddDataServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var redisConfiguration = ConfigurationOptions.Parse(
                configuration.GetConnectionString("Redis"));

            return ConnectionMultiplexer.Connect(redisConfiguration);
        });

        services.AddSingleton<IFileProvider>(new PhysicalFileProvider(
            Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")));

        var connectionString = configuration.GetConnectionString("Smartclean")
            ?? throw new InvalidOperationException(
                "Connection string 'Smartclean' was not found.");

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString));

        return services;
    }
}

