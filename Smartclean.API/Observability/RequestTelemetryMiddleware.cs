using System.Diagnostics;
using Microsoft.AspNetCore.Routing;

namespace Smartclean.API.Observability;

public sealed class RequestTelemetryMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, SmartcleanTelemetry telemetry)
    {
        var started = Stopwatch.GetTimestamp();
        var failed = false;
        try
        {
            await next(context);
        }
        catch
        {
            failed = true;
            throw;
        }
        finally
        {
            // The request wraps routing and exception handling to observe the final status.
            // Never use Request.Path, query strings, headers or route values as dimensions.
            var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unmatched";
            var aborted = context.RequestAborted.IsCancellationRequested;
            var status = aborted ? 499 : failed ? 500 : context.Response.StatusCode;
            telemetry.RecordRequest(route, context.Request.Method, status,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds, aborted);
        }
    }
}
