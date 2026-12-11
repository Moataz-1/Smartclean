namespace Smartclean.API.Middleware
{
    public class ExceptionsMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<ExceptionsMiddleware> _logger;

        public ExceptionsMiddleware(
            RequestDelegate next,
            ILogger<ExceptionsMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers["X-Content-Type-Options"] =
                    "nosniff";

                context.Response.Headers["X-Frame-Options"] =
                    "DENY";

                context.Response.Headers["Referrer-Policy"] =
                    "no-referrer";

                context.Response.Headers["X-Trace-Id"] =
                    context.TraceIdentifier;

                return Task.CompletedTask;
            });

            try
            {
                await _next(context);
            }
            catch (OperationCanceledException)
                when (context.RequestAborted.IsCancellationRequested)
            {
                _logger.LogDebug(
                    "Request cancelled. TraceId: {TraceId}",
                    context.TraceIdentifier);

                context.Abort();
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    "Unhandled exception. " +
                    "TraceId: {TraceId}, " +
                    "Method: {Method}, " +
                    "ExceptionType: {ExceptionType}, " +
                    "StackTrace: {StackTrace}",
                    context.TraceIdentifier,
                    context.Request.Method,
                    ex.GetType().FullName,
                    ex.StackTrace);

                if (context.Response.HasStarted)
                {
                    throw;
                }

                await HandleExceptionAsync(context, ex);
            }
        }

        private static async Task HandleExceptionAsync(
            HttpContext context,
            Exception exception)
        {
            context.Response.Clear();

            var statusCode = exception is BadHttpRequestException badRequest
                ? badRequest.StatusCode
                : StatusCodes.Status500InternalServerError;

            context.Response.StatusCode = statusCode;

            context.Response.Headers["Cache-Control"] =
                "no-store";

            var response = new
            {
                StatusCode = statusCode,

                StatusMessage = statusCode >= 500
                    ? "An unexpected server error occurred."
                    : "Invalid request.",

                TraceId = context.TraceIdentifier
            };

            await context.Response.WriteAsJsonAsync(
                response,
                cancellationToken: context.RequestAborted);
        }
    }
}