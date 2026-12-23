using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Smartclean.API.Observability;
using Smartclean.Application.Services;

namespace Smartclean.UnitTests;

public sealed class ObservabilityTests
{
    [Theory]
    [InlineData(200, "success")]
    [InlineData(401, "client_error")]
    [InlineData(403, "client_error")]
    [InlineData(429, "client_error")]
    [InlineData(503, "server_error")]
    public async Task RecordsFinalStatusAndDurationWithoutSensitiveRequestData(int code, string outcome)
    {
        using var provider = CreateProvider();
        using var probe = new MetricProbe(provider);
        var telemetry = provider.GetRequiredService<SmartcleanTelemetry>();
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/api/products/private-id";
        context.Request.QueryString = new QueryString("?token=secret-value");
        context.Request.Headers.Authorization = "Bearer secret-value";
        var route = new RouteEndpoint(_ => Task.CompletedTask,
            RoutePatternFactory.Parse("api/products/{id}"), 0, EndpointMetadataCollection.Empty, "Products");
        var middleware = new RequestTelemetryMiddleware(c =>
        {
            c.SetEndpoint(route);
            c.Response.StatusCode = code;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context, telemetry);

        var request = Assert.Single(probe.Read("smartclean.http.requests"));
        Assert.Equal(1d, request.Value);
        Assert.Equal("api/products/{id}", request.Tags["http.route"]);
        Assert.Equal(code, request.Tags["http.response.status_code"]);
        Assert.Equal(outcome, request.Tags["outcome"]);
        Assert.Equal(4, request.Tags.Count);
        Assert.DoesNotContain("private-id", string.Join(" ", request.Tags.Values));
        Assert.DoesNotContain("secret-value", string.Join(" ", request.Tags.Values));
        var duration = Assert.Single(probe.Read("smartclean.http.duration"));
        Assert.True(duration.Value >= 0);
    }

    [Fact]
    public async Task RecordsEscapedExceptionAndRethrows()
    {
        using var provider = CreateProvider();
        using var probe = new MetricProbe(provider);
        var context = new DefaultHttpContext();
        context.Request.Method = "UNRECOGNIZED";
        var middleware = new RequestTelemetryMiddleware(_ => throw new InvalidOperationException("private error"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            middleware.InvokeAsync(context, provider.GetRequiredService<SmartcleanTelemetry>()));
        var request = Assert.Single(probe.Read("smartclean.http.requests"));
        Assert.Equal(500, request.Tags["http.response.status_code"]);
        Assert.Equal("unmatched", request.Tags["http.route"]);
        Assert.Equal("_OTHER", request.Tags["http.request.method"]);
    }

    [Fact]
    public async Task RecordsAbortedRequestSeparately()
    {
        using var provider = CreateProvider();
        using var probe = new MetricProbe(provider);
        var context = new DefaultHttpContext { RequestAborted = new CancellationToken(true) };
        var middleware = new RequestTelemetryMiddleware(_ => throw new OperationCanceledException());
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            middleware.InvokeAsync(context, provider.GetRequiredService<SmartcleanTelemetry>()));
        var request = Assert.Single(probe.Read("smartclean.http.requests"));
        Assert.Equal(499, request.Tags["http.response.status_code"]);
        Assert.Equal("aborted", request.Tags["outcome"]);
    }

    [Fact]
    public async Task HealthPublisherRecordsOutageAndRecoveryWithoutErrorDetails()
    {
        using var provider = CreateProvider();
        using var probe = new MetricProbe(provider);
        var publisher = new HealthTelemetryPublisher(provider.GetRequiredService<SmartcleanTelemetry>(),
            NullLogger<HealthTelemetryPublisher>.Instance);
        HealthReport Report(HealthStatus status) => new(new Dictionary<string, HealthReportEntry>
        {
            ["redis"] = new(status, "private description", TimeSpan.FromMilliseconds(20), new Exception("secret"), null),
            ["postgresql"] = new(HealthStatus.Healthy, null, TimeSpan.FromMilliseconds(5), null, null),
            ["unbounded-name"] = new(HealthStatus.Unhealthy, null, TimeSpan.Zero, null, null)
        }, TimeSpan.FromMilliseconds(25));
        await publisher.PublishAsync(Report(HealthStatus.Unhealthy), CancellationToken.None);
        probe.Observe();
        Assert.Contains(probe.Read("smartclean.dependency.status"), m => m.Value == 0 && Equals(m.Tags["dependency"], "redis"));
        Assert.Contains(probe.Read("smartclean.dependency.status"), m => m.Value == 2 && Equals(m.Tags["dependency"], "postgresql"));
        Assert.DoesNotContain(probe.Read("smartclean.dependency.status"), m => Equals(m.Tags["dependency"], "unbounded-name"));
        await publisher.PublishAsync(Report(HealthStatus.Healthy), CancellationToken.None);
        probe.Observe();
        Assert.Equal(2d, probe.Read("smartclean.dependency.status").Last(m => Equals(m.Tags["dependency"], "redis")).Value);
        Assert.All(probe.Read("smartclean.dependency.check.duration"), m => Assert.Single(m.Tags));
    }

    [Theory]
    [InlineData(EmailJobResult.Sent, true, "sent")]
    [InlineData(EmailJobResult.Skipped, true, "skipped")]
    [InlineData(EmailJobResult.RetryableFailure, true, "retryable_failure")]
    [InlineData(EmailJobResult.PermanentFailure, true, "permanent_failure")]
    [InlineData(EmailJobResult.Sent, false, "state_update_failed")]
    public void WorkerOutcomesAreBounded(EmailJobResult result, bool persisted, string expected)
    {
        using var provider = CreateProvider();
        using var probe = new MetricProbe(provider);
        var telemetry = provider.GetRequiredService<SmartcleanTelemetry>();
        telemetry.RecordEmailResult(result, persisted);
        telemetry.RecordEmailQueueFailure();
        telemetry.RecordImageCleanupResult(false);
        telemetry.RecordImageDeletionFailure();
        var values = probe.Read("smartclean.worker.outcomes");
        Assert.Equal(4, values.Length);
        Assert.Equal(expected, values[0].Tags["outcome"]);
        Assert.Equal("queue_failure", values[1].Tags["outcome"]);
        Assert.Equal("failed", values[2].Tags["outcome"]);
        Assert.Equal("delete_failed", values[3].Tags["outcome"]);
        Assert.All(values, m => Assert.Equal(2, m.Tags.Count));
    }

    [Theory]
    [InlineData("http://example.invalid/v1/metrics")]
    [InlineData("https://user:password@example.invalid/v1/metrics")]
    [InlineData("https://example.invalid/wrong")]
    [InlineData("https://example.invalid/v1/metrics?token=secret")]
    [InlineData("file:///v1/metrics")]
    public void UnsafeOtlpConfigurationFailsFast(string endpoint)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Observability:OtlpMetricsEndpoint"] = endpoint }).Build();
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddSmartcleanObservability(config));
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://127.0.0.1:4318/v1/metrics")]
    [InlineData("https://collector.example.invalid/v1/metrics")]
    public void AcceptsDisabledOrExplicitSafeOtlpConfiguration(string endpoint)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Observability:OtlpMetricsEndpoint"] = endpoint }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSmartcleanObservability(config);
        if (endpoint.Length == 0)
        {
            using var provider = services.BuildServiceProvider();
            Assert.NotNull(provider.GetRequiredService<SmartcleanTelemetry>());
            Assert.Single(provider.GetServices<IHealthCheckPublisher>());
        }
    }

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddMetrics();
        services.AddSingleton<SmartcleanTelemetry>();
        return services.BuildServiceProvider();
    }

    private sealed record Sample(string Name, double Value, Dictionary<string, object?> Tags);
    private sealed class MetricProbe : IDisposable
    {
        private readonly MeterListener _listener = new();
        private readonly ConcurrentQueue<Sample> _samples = new();
        public MetricProbe(IServiceProvider services)
        {
            var factory = services.GetRequiredService<IMeterFactory>();
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == SmartcleanTelemetry.MeterName &&
                    ReferenceEquals(instrument.Meter.Scope, factory))
                    listener.EnableMeasurementEvents(instrument);
            };
            _listener.SetMeasurementEventCallback<long>(Capture);
            _listener.SetMeasurementEventCallback<int>(Capture);
            _listener.SetMeasurementEventCallback<double>(Capture);
            _listener.Start();
        }
        private void Capture<T>(Instrument instrument, T value, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state) where T : struct
        {
            var copy = new Dictionary<string, object?>();
            foreach (var tag in tags) copy.Add(tag.Key, tag.Value);
            _samples.Enqueue(new(instrument.Name, Convert.ToDouble(value), copy));
        }
        public Sample[] Read(string name) => _samples.Where(s => s.Name == name).ToArray();
        public void Observe() => _listener.RecordObservableInstruments();
        public void Dispose() => _listener.Dispose();
    }
}
