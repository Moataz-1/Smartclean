using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Smartclean.API.Observability;

public sealed class HealthTelemetryPublisher(
    SmartcleanTelemetry telemetry,
    ILogger<HealthTelemetryPublisher> logger) : IHealthCheckPublisher
{
    public Task PublishAsync(HealthReport report, CancellationToken cancellationToken)
    {
        foreach (var (name, entry) in report.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var changed = telemetry.RecordHealth(name, entry.Status, entry.Duration);
            if (changed != true) continue;

            if (entry.Status == HealthStatus.Healthy)
                logger.LogInformation("Dependency health changed. Dependency: {Dependency}, Status: {Status}", name, entry.Status);
            else
                logger.LogWarning("Dependency health changed. Dependency: {Dependency}, Status: {Status}", name, entry.Status);
        }
        return Task.CompletedTask;
    }
}
