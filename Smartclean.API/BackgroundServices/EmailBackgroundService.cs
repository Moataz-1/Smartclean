using Smartclean.Application.Interfaces;
using Smartclean.API.Observability;
using Smartclean.Application.Services;
using Smartclean.Domain.Enums;

namespace Smartclean.API.BackgroundServices
{
    public sealed class EmailBackgroundService
        : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;

        private readonly ILogger<EmailBackgroundService> _logger;
        private readonly SmartcleanTelemetry _telemetry;

        private static readonly TimeSpan PollingInterval =
            TimeSpan.FromSeconds(5);

        private static readonly TimeSpan ErrorDelay =
            TimeSpan.FromSeconds(10);

        private static readonly TimeSpan ProcessingTimeout =
            TimeSpan.FromSeconds(60);

        public EmailBackgroundService(
            IServiceScopeFactory scopeFactory,
            ILogger<EmailBackgroundService> logger,
            SmartcleanTelemetry telemetry)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
            _telemetry = telemetry;
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "Email background service started.");

            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    try
                    {
                        var processed = await ProcessNextAsync(
                            stoppingToken);

                        if (!processed)
                        {
                            await Task.Delay(
                                PollingInterval,
                                stoppingToken);
                        }
                    }
                    catch (OperationCanceledException)
                        when (stoppingToken.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        _telemetry.RecordEmailQueueFailure();
                        _logger.LogError(
                            "Email queue operation failed. ErrorType: {ErrorType}",
                            ex.GetType().Name);

                        await Task.Delay(
                            ErrorDelay,
                            stoppingToken);
                    }
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                // Graceful shutdown.
            }
            finally
            {
                _logger.LogInformation(
                    "Email background service stopped.");
            }
        }

        private async Task<bool> ProcessNextAsync(
            CancellationToken stoppingToken)
        {
            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var queueRepository = scope.ServiceProvider
                .GetRequiredService<IEmailQueueRepository>();

            var processor = scope.ServiceProvider
                .GetRequiredService<IEmailJobProcessor>();

            var job = await queueRepository
                .ClaimNextAsync(stoppingToken);

            if (job is null)
                return false;

            var lockId = job.LockId
                ?? throw new InvalidOperationException(
                    "Claimed email job has no lock.");

            EmailJobResult result;

            using var timeout =
                CancellationTokenSource.CreateLinkedTokenSource(
                    stoppingToken);

            timeout.CancelAfter(ProcessingTimeout);

            try
            {
                result = await processor.ProcessAsync(
                    job,
                    timeout.Token);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    "Email processing failed. JobId: {JobId}, ErrorType: {ErrorType}",
                    job.Id,
                    ex.GetType().Name);

                result = EmailJobResult.RetryableFailure;
            }
            using var completionTimeout =
            new CancellationTokenSource(
            TimeSpan.FromSeconds(10));

            await using var completionScope =
                _scopeFactory.CreateAsyncScope();

            var completionRepository =
                completionScope.ServiceProvider
                    .GetRequiredService<IEmailQueueRepository>();

            var updated = result switch
            {
                EmailJobResult.Sent =>
                    await completionRepository.CompleteAsync(
                        job.Id,
                        lockId,
                        EmailJobStatus.Sent,
                        completionTimeout.Token),

                EmailJobResult.Skipped =>
                    await completionRepository.CompleteAsync(
                        job.Id,
                        lockId,
                        EmailJobStatus.Skipped,
                        completionTimeout.Token),

                EmailJobResult.RetryableFailure =>
                    await completionRepository.FailAsync(
                        job.Id,
                        lockId,
                        true,
                        completionTimeout.Token),

                EmailJobResult.PermanentFailure =>
                    await completionRepository.FailAsync(
                        job.Id,
                        lockId,
                        false,
                        completionTimeout.Token),

                _ => throw new ArgumentOutOfRangeException(
                    nameof(result))
            };

            _telemetry.RecordEmailResult(result, updated);

            if (!updated)
            {
                _logger.LogWarning(
                    "Email job state could not be updated. JobId: {JobId}",
                    job.Id);
            }
            else
            {
                _logger.LogInformation(
                    "Email job processed. JobId: {JobId}, Result: {Result}",
                    job.Id,
                    result);
            }

            return true;
        }
    }
}
