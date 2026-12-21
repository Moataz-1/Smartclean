using Smartclean.API.Helper;
using System.Globalization;
using System.Threading.RateLimiting;

namespace Smartclean.API.Extensions
{
    public static class RateLimitingServiceExtensions
    {
        public static IServiceCollection AddSmartcleanRateLimiting(
            this IServiceCollection services)
        {
            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode =
                    StatusCodes.Status429TooManyRequests;

                // Global Rate Limiting

                options.GlobalLimiter =
                    PartitionedRateLimiter
                        .Create<HttpContext, string>(context =>
                            CreateLimiter(
                                context,
                                120,
                                TimeSpan.FromMinutes(1)));

                // Login

                options.AddPolicy(
                    RateLimitPolicies.Login,
                    context => CreateLimiter(
                        context,
                        10,
                        TimeSpan.FromMinutes(1)));

                // Registration

                options.AddPolicy(
                    RateLimitPolicies.Register,
                    context => CreateLimiter(
                        context,
                        5,
                        TimeSpan.FromMinutes(10)));

                // Forgot Password

                options.AddPolicy(
                    RateLimitPolicies.ForgotPassword,
                    context => CreateLimiter(
                        context,
                        5,
                        TimeSpan.FromMinutes(10)));

                // Accept Invitation

                options.AddPolicy(
                    RateLimitPolicies.AcceptInvitation,
                    context => CreateLimiter(
                        context,
                        10,
                        TimeSpan.FromMinutes(5)));

                // Reset Password

                options.AddPolicy(
                    RateLimitPolicies.ResetPassword,
                    context => CreateLimiter(
                        context,
                        10,
                        TimeSpan.FromMinutes(5)));

                // Rejected Requests

                options.OnRejected = async (
                    context,
                    cancellationToken) =>
                {
                    var response =
                        context.HttpContext.Response;

                    response.StatusCode =
                        StatusCodes.Status429TooManyRequests;

                    if (context.Lease.TryGetMetadata(
                        MetadataName.RetryAfter,
                        out var retryAfter))
                    {
                        response.Headers["Retry-After"] =
                            Math.Ceiling(
                                retryAfter.TotalSeconds)
                            .ToString(
                                CultureInfo.InvariantCulture);
                    }

                    response.Headers["Cache-Control"] =
                        "no-store";

                    await response.WriteAsJsonAsync(
                        new ResponseAPI(
                            429,
                            "Too many requests. " +
                            "Please try again later."),
                        cancellationToken: cancellationToken);
                };
            });

            return services;
        }

        private static RateLimitPartition<string> CreateLimiter(
            HttpContext context,
            int permitLimit,
            TimeSpan window)
        {
            var ipAddress = context.Connection
                .RemoteIpAddress;

            if (ipAddress?.IsIPv4MappedToIPv6 == true)
            {
                ipAddress = ipAddress.MapToIPv4();
            }

            var partitionKey =
                ipAddress?.ToString() ?? "unknown";

            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = window,
                    QueueLimit = 0,
                    QueueProcessingOrder =
                        QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true
                });
        }
    }
}