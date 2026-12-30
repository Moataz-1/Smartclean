using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Smartclean.API.BackgroundServices;
using Smartclean.API.Observability;
using Smartclean.Application.Interfaces;
using Smartclean.Application.Services;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;
using Smartclean.IntegrationTests.Fixtures;

namespace Smartclean.IntegrationTests.EmailQueue;

public sealed class EmailBackgroundServiceTests
{
    [Theory]
    [InlineData(EmailJobResult.Sent, EmailJobStatus.Sent, null)]
    [InlineData(EmailJobResult.Skipped, EmailJobStatus.Skipped, null)]
    [InlineData(EmailJobResult.RetryableFailure, null, true)]
    [InlineData(EmailJobResult.PermanentFailure, null, false)]
    public async Task ProcessesClaimedJobAndPersistsTheMappedResult(
        EmailJobResult processorResult,
        EmailJobStatus? expectedStatus,
        bool? expectedRetryable)
    {
        var job = CreateClaimedJob();
        var queue = new SingleJobQueue(job);
        var processor = new ControlledProcessor((_, _) =>
            Task.FromResult(processorResult));
        var (provider, queueScopes, processorScopes) =
            CreateProvider(queue, processor);
        await using (provider)
        {
            var service = CreateService(provider);
            await service.StartAsync(CancellationToken.None);

            var update = await queue.Update.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            await service.StopAsync(CancellationToken.None);

            Assert.Equal(processorResult, update.Result);
            Assert.Equal(expectedStatus, update.Status);
            Assert.Equal(expectedRetryable, update.Retryable);
            Assert.Equal(1, processor.CallCount);
            Assert.InRange(queueScopes(), 2, 3);
            Assert.InRange(processorScopes(), 1, 2);
        }
    }

    [Fact]
    public async Task ProcessorExceptionIsScheduledAsRetryableFailure()
    {
        var queue = new SingleJobQueue(CreateClaimedJob());
        var processor = new ControlledProcessor((_, _) =>
            throw new IOException("Simulated SMTP transport failure."));
        var (provider, _, _) = CreateProvider(queue, processor);
        await using (provider)
        {
            var service = CreateService(provider);
            await service.StartAsync(CancellationToken.None);

            var update = await queue.Update.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            await service.StopAsync(CancellationToken.None);

            Assert.Null(update.Status);
            Assert.True(update.Retryable);
        }
    }

    [Fact]
    public async Task DatabaseFailureDoesNotEscapeAndServiceStopsCleanly()
    {
        var queue = new SingleJobQueue(CreateClaimedJob())
        {
            ClaimError = new InvalidOperationException("Simulated database outage.")
        };
        var processor = new ControlledProcessor((_, _) =>
            Task.FromResult(EmailJobResult.Sent));
        var (provider, _, _) = CreateProvider(queue, processor);
        await using (provider)
        {
            var service = CreateService(provider);
            await service.StartAsync(CancellationToken.None);
            await queue.ClaimStarted.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);

            await service.StopAsync(CancellationToken.None);

            Assert.Equal(1, queue.ClaimCount);
            Assert.Equal(0, processor.CallCount);
        }
    }

    [Fact]
    public async Task ShutdownAfterSuccessfulSendStillPersistsCompletion()
    {
        var queue = new SingleJobQueue(CreateClaimedJob());
        var processorStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var processor = new ControlledProcessor(async (_, token) =>
        {
            processorStarted.TrySetResult();
            var canceled = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = token.Register(
                () => canceled.TrySetResult());
            await canceled.Task;
            return EmailJobResult.Sent;
        });
        var (provider, _, _) = CreateProvider(queue, processor);
        await using (provider)
        {
            var service = CreateService(provider);
            await service.StartAsync(CancellationToken.None);
            await processorStarted.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);

            await service.StopAsync(CancellationToken.None);

            var update = await queue.Update.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            Assert.Equal(EmailJobStatus.Sent, update.Status);
            Assert.Null(update.Retryable);
        }
    }

    private static EmailBackgroundService CreateService(
        IServiceProvider provider) =>
        new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<ILogger<EmailBackgroundService>>(),
            provider.GetRequiredService<SmartcleanTelemetry>());

    private static (ServiceProvider Provider, Func<int> QueueScopes, Func<int> ProcessorScopes)
        CreateProvider(SingleJobQueue queue, ControlledProcessor processor)
    {
        var queueScopeCount = 0;
        var processorScopeCount = 0;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMetrics();
        services.AddSingleton<SmartcleanTelemetry>();
        services.AddScoped<IEmailQueueRepository>(_ =>
        {
            Interlocked.Increment(ref queueScopeCount);
            return queue;
        });
        services.AddScoped<IEmailJobProcessor>(_ =>
        {
            Interlocked.Increment(ref processorScopeCount);
            return processor;
        });
        var provider = services.BuildServiceProvider(validateScopes: true);

        return (
            provider,
            () => Volatile.Read(ref queueScopeCount),
            () => Volatile.Read(ref processorScopeCount));
    }

    private static EmailJob CreateClaimedJob() => new()
    {
        Id = Guid.NewGuid(),
        Type = EmailJobType.PasswordReset,
        Status = EmailJobStatus.Processing,
        LockId = Guid.NewGuid(),
        LockedUntilUtc = DateTime.UtcNow.AddMinutes(2)
    };

    private sealed class ControlledProcessor(
        Func<EmailJob, CancellationToken, Task<EmailJobResult>> process)
        : IEmailJobProcessor
    {
        private int _callCount;

        public int CallCount => Volatile.Read(ref _callCount);

        public Task<EmailJobResult> ProcessAsync(
            EmailJob job,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _callCount);
            return process(job, cancellationToken);
        }
    }

    private sealed class SingleJobQueue(EmailJob job)
        : IEmailQueueRepository
    {
        private int _claimCount;

        public int ClaimCount => Volatile.Read(ref _claimCount);
        public Exception? ClaimError { get; init; }
        public TaskCompletionSource ClaimStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<(EmailJobResult Result,
            EmailJobStatus? Status,
            bool? Retryable)> Update { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<EmailJob?> ClaimNextAsync(
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _claimCount);
            ClaimStarted.TrySetResult();
            if (ClaimError is not null)
            {
                throw ClaimError;
            }

            return Task.FromResult<EmailJob?>(
                ClaimCount == 1 ? job : null);
        }

        public Task<bool> CompleteAsync(
            Guid jobId,
            Guid lockId,
            EmailJobStatus status,
            CancellationToken cancellationToken = default)
        {
            Update.TrySetResult((
                status == EmailJobStatus.Sent
                    ? EmailJobResult.Sent
                    : EmailJobResult.Skipped,
                status,
                null));
            return Task.FromResult(true);
        }

        public Task<bool> FailAsync(
            Guid jobId,
            Guid lockId,
            bool retryable,
            CancellationToken cancellationToken = default)
        {
            Update.TrySetResult((
                retryable
                    ? EmailJobResult.RetryableFailure
                    : EmailJobResult.PermanentFailure,
                null,
                retryable));
            return Task.FromResult(true);
        }

        public Task<Guid> EnqueuePasswordResetAsync(
            string email,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Guid> EnqueueEmailConfirmationAsync(
            string userId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Guid> EnqueueInvitationAsync(
            string userId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
