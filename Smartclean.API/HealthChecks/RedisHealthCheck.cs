using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace Smartclean.API.HealthChecks
{
    public class RedisHealthCheck : IHealthCheck
    {
        private readonly IServiceProvider _serviceProvider;

        public RedisHealthCheck(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            var redis = _serviceProvider
                .GetRequiredService<IConnectionMultiplexer>();

            await redis.GetDatabase()
                .PingAsync()
                .WaitAsync(cancellationToken);

            return HealthCheckResult.Healthy();
        }
    }
}