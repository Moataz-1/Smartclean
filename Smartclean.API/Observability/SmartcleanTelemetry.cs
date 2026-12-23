using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Smartclean.Application.Services;

namespace Smartclean.API.Observability;

/// <summary>Bounded, process-local metric dimensions; never record user IDs, URLs, credentials or message contents.</summary>
public sealed class SmartcleanTelemetry
{
    public const string MeterName = "Smartclean.Observability";
    private readonly Counter<long> _requests;
    private readonly Histogram<double> _requestDuration;
    private readonly Histogram<double> _healthDuration;
    private readonly Counter<long> _workerOutcomes;
    private readonly ConcurrentDictionary<string, int> _health = new();

    public SmartcleanTelemetry(IMeterFactory factory)
    {
        var meter = factory.Create(MeterName);
        _requests = meter.CreateCounter<long>("smartclean.http.requests", "{request}");
        _requestDuration = meter.CreateHistogram<double>("smartclean.http.duration", "ms");
        _healthDuration = meter.CreateHistogram<double>("smartclean.dependency.check.duration", "ms");
        meter.CreateObservableGauge<int>(
            "smartclean.dependency.status",
            () => _health.Select(entry => new Measurement<int>(entry.Value,
                new KeyValuePair<string, object?>("dependency", entry.Key))).ToArray(),
            description: "0 unhealthy, 1 degraded, 2 healthy; absent until first check");
        _workerOutcomes = meter.CreateCounter<long>("smartclean.worker.outcomes", "{operation}");
    }

    public void RecordRequest(string routeTemplate, string method, int statusCode, double elapsedMs, bool aborted)
    {
        var tags = new TagList
        {
            { "http.route", routeTemplate },
            { "http.request.method", method switch
                { "GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "HEAD" or "OPTIONS" => method, _ => "_OTHER" } },
            { "http.response.status_code", statusCode },
            { "outcome", aborted ? "aborted" : statusCode >= 500 ? "server_error" : statusCode >= 400 ? "client_error" : "success" }
        };
        _requests.Add(1, tags);
        _requestDuration.Record(elapsedMs, tags);
    }

    public bool? RecordHealth(string dependency, HealthStatus status, TimeSpan duration)
    {
        if (dependency is not ("postgresql" or "redis")) return null;
        var current = (int)status;
        var previous = _health.GetValueOrDefault(dependency, -1);
        _health[dependency] = current;
        _healthDuration.Record(duration.TotalMilliseconds,
            new KeyValuePair<string, object?>("dependency", dependency));
        return previous != current;
    }

    public void RecordEmailResult(EmailJobResult result, bool persisted) =>
        RecordWorker("email", !persisted ? "state_update_failed" : result switch
        {
            EmailJobResult.Sent => "sent",
            EmailJobResult.Skipped => "skipped",
            EmailJobResult.RetryableFailure => "retryable_failure",
            EmailJobResult.PermanentFailure => "permanent_failure",
            _ => "unknown"
        });

    public void RecordEmailQueueFailure() => RecordWorker("email", "queue_failure");
    public void RecordImageCleanupResult(bool success) => RecordWorker("image_cleanup", success ? "completed" : "failed");
    public void RecordImageDeletionFailure() => RecordWorker("image_cleanup", "delete_failed");

    private void RecordWorker(string worker, string outcome) =>
        _workerOutcomes.Add(1,
            new KeyValuePair<string, object?>("worker", worker),
            new KeyValuePair<string, object?>("outcome", outcome));
}
