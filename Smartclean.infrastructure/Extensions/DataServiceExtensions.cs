using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Smartclean.infrastructure.Data;
using StackExchange.Redis;

namespace Smartclean.infrastructure.Extensions;

public static class DataServiceExtensions
{
    public static IServiceCollection AddDataServices(
    this IServiceCollection services,
    IConfiguration configuration)
    {
        var connectionString = configuration
            .GetConnectionString("Smartclean");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'Smartclean' is required.");
        }

        var redisConnectionString = configuration
            .GetConnectionString("Redis");

        if (string.IsNullOrWhiteSpace(redisConnectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'Redis' is required.");
        }

        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var redisConfiguration =
                ConfigurationOptions.Parse(redisConnectionString);

            return ConnectionMultiplexer.Connect(redisConfiguration);
        });

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString));

        return services;
    }
}

