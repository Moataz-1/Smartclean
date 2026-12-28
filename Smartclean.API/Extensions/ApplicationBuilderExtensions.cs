using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;
using Smartclean.API.Middleware;
using Smartclean.API.Observability;

namespace Smartclean.API.Extensions;

public static class ApplicationBuilderExtensions
{
    public static WebApplication UseApiPipeline(
        this WebApplication app)
    {
        app.UseMiddleware<RequestTelemetryMiddleware>();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseMiddleware<ExceptionsMiddleware>();

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseHttpsRedirection();

        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI(options =>
            {
                options.DocumentTitle = "Smartclean – Schnittstellendokumentation";
                options.SwaggerEndpoint("v1/swagger.json", "Smartclean – Schnittstellen");
            });
        }

        app.UseRouting();

        app.UseCors("CORSPolicy");

        app.UseStatusCodePages(async statusContext =>
        {
            var context = statusContext.HttpContext;
            var statusCode = context.Response.StatusCode;

            var message = statusCode switch
            {
                400 => "Bad request.",
                401 => "Authentication required.",
                403 => "Access denied.",
                404 => "Resource not found.",
                405 => "Method not allowed.",
                429 => "Too many requests.",
                500 => "Internal server error.",
                503 => "Service unavailable.",
                _ => "Request failed."
            };

            context.Response.Headers["Cache-Control"] =
                "no-store";

            await context.Response.WriteAsJsonAsync(
                new
                {
                    StatusCode = statusCode,
                    StatusMessage = message,
                    TraceId = context.TraceIdentifier
                },
                cancellationToken: context.RequestAborted);
        });

        app.UseRateLimiter();

        app.UseAuthentication();

        app.UseAuthorization();

        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = app.Services
        .GetRequiredService<PhysicalFileProvider>(),

            OnPrepareResponse = context =>
            {
                context.Context.Response.Headers["Cache-Control"] =
                    "private, no-store";
            }
        });
        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = _ => false
        }).AllowAnonymous();

        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = registration =>
                registration.Tags.Contains("ready")
        }).AllowAnonymous();

        app.MapControllers();

        return app;
    }
}
