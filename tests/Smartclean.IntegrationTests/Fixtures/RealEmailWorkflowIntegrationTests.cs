using System.Collections.Concurrent;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Smartclean.API.BackgroundServices;
using Smartclean.API.Observability;
using Smartclean.Application.Interfaces;
using Smartclean.Application.Services;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Repositories;
using Smartclean.infrastructure.Services;
using Smartclean.IntegrationTests.Fixtures;
using StackExchange.Redis;
using Xunit;

namespace Smartclean.IntegrationTests.EmailWorkflow;

[Collection(RealEmailIntegrationCollection.Name)]
public sealed class RealEmailWorkflowIntegrationTests : PostgreSqlIntegrationTestBase
{
    private readonly RealRedisFixture _realRedis;
    private readonly LocalSmtpServerFixture _smtp;
    private readonly ConcurrentQueue<string> _backgroundServiceErrors = new();

    public RealEmailWorkflowIntegrationTests(
        PostgreSqlDatabaseFixture database,
        RealRedisFixture realRedis,
        LocalSmtpServerFixture smtp)
        : base(
            database,
            realRedis.Connection,
            smtp.CreateEmailSettings(),
            configuration => new EmailService(configuration))
    {
        _realRedis = realRedis;
        _smtp = smtp;
    }

    [Fact]
    public async Task BackgroundServiceSendsConfirmationResetAndInvitationThroughRealInfrastructure()
    {
        _smtp.Reset();
        var confirmationUser = await CreateUserAsync(
            role: null,
            emailConfirmed: false,
            isApproved: false,
            userId: NewRunScopedUserId());
        var resetUser = await CreateUserAsync(
            role: AppRoles.Customer,
            emailConfirmed: true,
            isApproved: true,
            userId: NewRunScopedUserId());
        var invitationUser = await CreateUserAsync(
            role: AppRoles.Employee,
            emailConfirmed: false,
            isApproved: true,
            withPassword: false,
            userId: NewRunScopedUserId());
        var actor = await CreateUserAsync(role: AppRoles.Admin);

        var confirmationJobId = await QueueConfirmationThroughLoginAsync(
            confirmationUser);
        var resetJobId = await QueuePasswordResetAsync(resetUser);
        var conflictingResetJobId = await QueuePasswordResetAsync(resetUser);
        await QueueInvitationThroughRepositoryAsync(invitationUser, actor);
        var invitationJobId = await FindJobIdAsync(
            EmailJobType.Invitation,
            invitationUser.Id);

        var jobIds = new[]
        {
            confirmationJobId,
            resetJobId,
            conflictingResetJobId,
            invitationJobId
        };
        var worker = new EmailBackgroundService(
            Services.GetRequiredService<IServiceScopeFactory>(),
            Services.GetRequiredService<ILogger<EmailBackgroundService>>(),
            Services.GetRequiredService<SmartcleanTelemetry>());

        await worker.StartAsync(CancellationToken.None);
        IReadOnlyList<EmailJob> completed;
        try
        {
            completed = await WaitForTerminalJobsAsync(
                jobIds,
                TimeSpan.FromSeconds(30));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
            worker.Dispose();
        }

        Assert.Equal(EmailJobStatus.Sent, Find(completed, confirmationJobId).Status);
        Assert.Equal(EmailJobStatus.Sent, Find(completed, resetJobId).Status);
        Assert.Equal(EmailJobStatus.Skipped, Find(completed, conflictingResetJobId).Status);
        Assert.Equal(EmailJobStatus.Sent, Find(completed, invitationJobId).Status);
        Assert.All(completed, job =>
        {
            Assert.Null(job.RecipientEmail);
            Assert.Null(job.UserId);
        });

        var exchanges = _smtp.Exchanges;
        Assert.Equal(3, exchanges.Count(exchange => exchange.Accepted));
        Assert.All(exchanges.Where(exchange => exchange.Accepted), exchange =>
        {
            Assert.True(exchange.Tls);
            Assert.True(exchange.Authenticated);
        });

        var redis = _realRedis.Connection.GetDatabase();
        Assert.True(await redis.KeyExistsAsync(
            $"smartclean:email-send:confirmation:{confirmationUser.Id}"));
        Assert.True(await redis.KeyExistsAsync(
            $"smartclean:password-reset:{resetUser.Id}"));
        Assert.True(await redis.KeyExistsAsync(
            $"smartclean:email-send:invitation:{invitationUser.Id}"));
        Assert.True(await redis.KeyExistsAsync(
            $"email-confirmation:{confirmationUser.Id}"));
        Assert.True(await redis.KeyExistsAsync(
            $"invitation:{invitationUser.Id}"));
    }

    [Fact]
    public async Task TemporarySmtpFailureRetriesTheSameJobAndEventuallySends()
    {
        _smtp.Reset();
        _smtp.EnqueueScenario(new LocalSmtpScenario(DataResponseCode: 450));
        var user = await CreateUserAsync(
            role: AppRoles.Customer,
            userId: NewRunScopedUserId());
        var jobId = await QueuePasswordResetAsync(user);

        var firstWorker = CreateWorker();
        await firstWorker.StartAsync(CancellationToken.None);
        try
        {
            var pending = await WaitForJobConditionAsync(
                jobId,
                job => job.Status == EmailJobStatus.Pending &&
                    job.Attempts == 1 &&
                    job.NextAttemptAtUtc > DateTime.UtcNow,
                "the first retry scheduled after one transient failure",
                TimeSpan.FromSeconds(15));
            Assert.Equal(1, pending.Attempts);
        }
        finally
        {
            await firstWorker.StopAsync(CancellationToken.None);
            firstWorker.Dispose();
        }

        await using (var context = Database.CreateDbContext())
        {
            await context.EmailJobs
                .Where(job => job.Id == jobId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(job => job.NextAttemptAtUtc, DateTime.UtcNow));
        }

        var secondWorker = CreateWorker();
        await secondWorker.StartAsync(CancellationToken.None);
        EmailJob sent;
        try
        {
            sent = await WaitForJobStatusAsync(
                jobId,
                EmailJobStatus.Sent,
                TimeSpan.FromSeconds(15));
        }
        finally
        {
            await secondWorker.StopAsync(CancellationToken.None);
            secondWorker.Dispose();
        }

        Assert.Equal(2, sent.Attempts);
        Assert.Null(sent.RecipientEmail);
        Assert.Single(_smtp.Exchanges, exchange => exchange.Accepted);
        Assert.Equal(2, _smtp.Exchanges.Count);
    }

    [Fact]
    public async Task ExhaustedRetryableSmtpFailuresBecomeFailedAndClearPayload()
    {
        _smtp.Reset();
        _smtp.EnqueueScenario(new LocalSmtpScenario(DataResponseCode: 450));
        var user = await CreateUserAsync(
            role: AppRoles.Customer,
            userId: NewRunScopedUserId());
        var jobId = await QueuePasswordResetAsync(user);

        await using (var context = Database.CreateDbContext())
        {
            await context.EmailJobs
                .Where(job => job.Id == jobId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(job => job.Attempts, 3)
                    .SetProperty(job => job.NextAttemptAtUtc, DateTime.UtcNow));
        }

        var worker = CreateWorker();
        await worker.StartAsync(CancellationToken.None);
        EmailJob failed;
        try
        {
            failed = await WaitForJobStatusAsync(
                jobId,
                EmailJobStatus.Failed,
                TimeSpan.FromSeconds(15));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
            worker.Dispose();
        }

        Assert.Equal(4, failed.Attempts);
        Assert.Null(failed.RecipientEmail);
        Assert.Null(failed.UserId);
        Assert.Single(_smtp.Exchanges);
        Assert.False(_smtp.Exchanges.Single().Accepted);
    }

    [Fact]
    public async Task ExpiredProcessingLockIsReclaimedAndCompleted()
    {
        _smtp.Reset();
        var user = await CreateUserAsync(
            role: AppRoles.Customer,
            userId: NewRunScopedUserId());
        var jobId = await QueuePasswordResetAsync(user);
        using (var claimScope = Services.CreateScope())
        {
            var repository = claimScope.ServiceProvider
                .GetRequiredService<IEmailQueueRepository>();
            var claimed = await repository.ClaimNextAsync();
            Assert.NotNull(claimed);
            Assert.Equal(jobId, claimed!.Id);
        }

        await using (var context = Database.CreateDbContext())
        {
            await context.EmailJobs
                .Where(job => job.Id == jobId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(job => job.LockedUntilUtc, DateTime.UtcNow.AddSeconds(-1)));
        }

        var worker = CreateWorker();
        await worker.StartAsync(CancellationToken.None);
        EmailJob completed;
        try
        {
            completed = await WaitForJobStatusAsync(
                jobId,
                EmailJobStatus.Sent,
                TimeSpan.FromSeconds(15));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
            worker.Dispose();
        }

        Assert.Equal(2, completed.Attempts);
        Assert.Null(completed.LockId);
        Assert.Null(completed.LockedUntilUtc);
        Assert.Null(completed.RecipientEmail);
    }

    private async Task<Guid> QueueConfirmationThroughLoginAsync(AppUser user)
    {
        using var scope = Services.CreateScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthRepository>();
        var result = await auth.LoginAsync(new LoginDTO
        {
            Email = user.Email!,
            Password = "Test!Password-123"
        });
        Assert.False(result.Success);

        return await FindJobIdAsync(EmailJobType.EmailConfirmation, user.Id);
    }

    private async Task<Guid> QueuePasswordResetAsync(AppUser user)
    {
        using var scope = Services.CreateScope();
        var queue = scope.ServiceProvider.GetRequiredService<IEmailQueueRepository>();
        return await queue.EnqueuePasswordResetAsync(user.Email!);
    }

    private async Task QueueInvitationThroughRepositoryAsync(
        AppUser target,
        AppUser actor)
    {
        using var scope = Services.CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<UserManagementRepository>();
        Assert.Equal(
            InvitationStatus.Queued,
            await repository.SendInvitationAsync(target.Id, actor.Id));
    }

    private async Task<Guid> FindJobIdAsync(EmailJobType type, string userId)
    {
        await using var context = Database.CreateDbContext();
        return await context.EmailJobs.AsNoTracking()
            .Where(job => job.Type == type && job.UserId == userId)
            .Select(job => job.Id)
            .SingleAsync();
    }

    private EmailBackgroundService CreateWorker() => new(
        Services.GetRequiredService<IServiceScopeFactory>(),
        new RedactedBackgroundServiceLogger(_backgroundServiceErrors),
        Services.GetRequiredService<SmartcleanTelemetry>());

    private Task<EmailJob> WaitForJobStatusAsync(
        Guid jobId,
        EmailJobStatus status,
        TimeSpan timeout) =>
        WaitForJobConditionAsync(
            jobId,
            job => job.Status == status,
            $"status {status}",
            timeout);

    private async Task<EmailJob> WaitForJobConditionAsync(
        Guid jobId,
        Func<EmailJob, bool> condition,
        string expectedCondition,
        TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow.Add(timeout);
        EmailJob? lastObserved = null;
        while (DateTime.UtcNow < deadline)
        {
            await using var context = Database.CreateDbContext();
            lastObserved = await context.EmailJobs.AsNoTracking()
                .SingleAsync(candidate => candidate.Id == jobId);
            if (condition(lastObserved))
            {
                return lastObserved;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100));
        }

        throw CreateWorkflowTimeout(
            $"Email job did not reach {expectedCondition} before the test deadline.",
            lastObserved is { } job ? new[] { job } : Array.Empty<EmailJob>(),
            new[] { jobId });
    }

    private async Task<IReadOnlyList<EmailJob>> WaitForTerminalJobsAsync(
        IReadOnlyCollection<Guid> jobIds,
        TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow.Add(timeout);
        IReadOnlyList<EmailJob> lastObserved = Array.Empty<EmailJob>();
        while (DateTime.UtcNow < deadline)
        {
            await using var context = Database.CreateDbContext();
            lastObserved = await context.EmailJobs.AsNoTracking()
                .Where(job => jobIds.Contains(job.Id))
                .ToListAsync();
            if (lastObserved.Count == jobIds.Count && lastObserved.All(job =>
                    job.Status is EmailJobStatus.Sent or EmailJobStatus.Skipped or EmailJobStatus.Failed))
            {
                return lastObserved;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100));
        }

        throw CreateWorkflowTimeout(
            "The complete email workflow did not reach terminal states.",
            lastObserved,
            jobIds);
    }

    private TimeoutException CreateWorkflowTimeout(
        string message,
        IEnumerable<EmailJob> observedJobs,
        IEnumerable<Guid> requestedJobIds)
    {
        var jobs = observedJobs.ToArray();
        var missingJobIds = requestedJobIds
            .Except(jobs.Select(job => job.Id))
            .ToArray();
        var jobDetails = jobs.Length == 0
            ? "none observed"
            : string.Join(" || ", jobs.Select(FormatJobDiagnostic));
        var smtpExchanges = _smtp.Exchanges;
        var backgroundErrors = _backgroundServiceErrors.ToArray();
        var smtpDiagnostics = _smtp.ServerDiagnostics;

        return new TimeoutException(
            $"{message} Jobs=[{jobDetails}]; MissingJobIds=[{string.Join(",", missingJobIds)}]; " +
            $"SMTPConnections={_smtp.ConnectionCount}; SMTPExchanges={smtpExchanges.Count}; " +
            $"SMTPAccepted={smtpExchanges.Count(exchange => exchange.Accepted)}; " +
            $"BackgroundServiceErrors=[{string.Join(" || ", backgroundErrors)}]; " +
            $"SMTPServerDiagnostics=[{string.Join(" || ", smtpDiagnostics)}].");
    }

    private static string FormatJobDiagnostic(EmailJob job) =>
        $"JobId={job.Id}; JobType={job.Type}; Status={job.Status}; Attempts={job.Attempts}; " +
        $"NextAttemptAtUtc={job.NextAttemptAtUtc:O}; LockedUntilUtc={FormatTimestamp(job.LockedUntilUtc)}; " +
        $"LastError={FormatLastError(job.LastError)}; ProcessedAtUtc={FormatTimestamp(job.ProcessedAtUtc)}";

    private static string FormatTimestamp(DateTime? value) =>
        value?.ToString("O") ?? "null";

    private static string FormatLastError(string? error) => error switch
    {
        null => "null",
        "TransientFailure" or "PermanentFailure" or "LockExpired" => error,
        _ => "[redacted]"
    };

    private static EmailJob Find(
        IEnumerable<EmailJob> jobs,
        Guid jobId) =>
        Assert.Single(jobs, job => job.Id == jobId);

    private string NewRunScopedUserId() =>
        $"test-{_realRedis.RunId}-{Guid.NewGuid():N}";

    private sealed class RedactedBackgroundServiceLogger(
        ConcurrentQueue<string> diagnostics) : ILogger<EmailBackgroundService>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) =>
            logLevel >= LogLevel.Warning;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var fields = state is IEnumerable<KeyValuePair<string, object?>> values
                ? values
                : Enumerable.Empty<KeyValuePair<string, object?>>();
            var template = fields
                .FirstOrDefault(field => field.Key == "{OriginalFormat}")
                .Value?.ToString() ?? "Unstructured background-service log";
            var errorType = fields
                .FirstOrDefault(field => field.Key == "ErrorType")
                .Value?.ToString() ?? "none";
            diagnostics.Enqueue(
                $"Level={logLevel}; Template={template}; ErrorType={errorType}");
        }
    }
}
