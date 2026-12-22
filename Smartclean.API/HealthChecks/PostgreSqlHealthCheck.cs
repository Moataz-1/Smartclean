using Microsoft.Extensions.Diagnostics.HealthChecks;
using Smartclean.infrastructure.Data;

namespace Smartclean.API.HealthChecks
{
    public class PostgreSqlHealthCheck : IHealthCheck
    {
        private readonly AppDbContext _context;

        public PostgreSqlHealthCheck(AppDbContext context)
        {
            _context = context;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            var canConnect = await _context.Database
                .CanConnectAsync(cancellationToken);

            return canConnect
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy();
        }
    }
}