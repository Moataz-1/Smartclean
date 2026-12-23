using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Smartclean.API.HealthChecks;

/// <summary>A bounded, independent connectivity probe. Do not change application query timeouts.</summary>
public sealed class PostgreSqlHealthCheck(IConfiguration configuration) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        // EF CanConnectAsync may wait on the normal application pool and its longer
        // timeouts. A dedicated non-pooled connection makes readiness fail promptly
        // even when an existing server stops responding.
        var settings = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("Smartclean"))
        {
            Pooling = false,
            Timeout = 2,
            CommandTimeout = 2,
            CancellationTimeout = 1000
        };

        try
        {
            await using var connection = new NpgsqlConnection(settings.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT 1", connection);
            var result = await command.ExecuteScalarAsync(cancellationToken);
            return result is int value && value == 1
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy();
        }
        catch (NpgsqlException)
        {
            return HealthCheckResult.Unhealthy();
        }
        catch (TimeoutException)
        {
            return HealthCheckResult.Unhealthy();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy();
        }
    }
}
