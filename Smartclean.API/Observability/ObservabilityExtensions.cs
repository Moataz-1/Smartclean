using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

namespace Smartclean.API.Observability;

public static class ObservabilityExtensions
{
    public static IServiceCollection AddSmartcleanObservability(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMetrics();
        services.AddSingleton<SmartcleanTelemetry>();
        services.AddSingleton<IHealthCheckPublisher, HealthTelemetryPublisher>();
        services.Configure<HealthCheckPublisherOptions>(options =>
        {
            options.Delay = TimeSpan.FromSeconds(5);
            options.Period = TimeSpan.FromSeconds(15);
            options.Timeout = TimeSpan.FromSeconds(12);
            options.Predicate = registration => registration.Tags.Contains("ready");
        });

        var endpoint = configuration["Observability:OtlpMetricsEndpoint"];
        // No external export unless explicitly enabled. No public metrics endpoint.
        if (string.IsNullOrWhiteSpace(endpoint)) return services;
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || uri.AbsolutePath != "/v1/metrics")
        {
            throw new InvalidOperationException("Observability requires an HTTPS OTLP metrics endpoint (HTTP allowed on loopback only) ending in /v1/metrics.");
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("Smartclean.API"))
            .WithMetrics(metrics => metrics
                .AddMeter(SmartcleanTelemetry.MeterName, "System.Runtime")
                .AddOtlpExporter((exporter, reader) =>
                {
                    exporter.Endpoint = uri;
                    exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
                    exporter.TimeoutMilliseconds = 5000;
                    reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = 10000;
                }));
        return services;
    }
}
