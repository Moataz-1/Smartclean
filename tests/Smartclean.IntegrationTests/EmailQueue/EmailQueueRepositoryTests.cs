using Microsoft.EntityFrameworkCore;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Repositories;
using Smartclean.IntegrationTests.Fixtures;

namespace Smartclean.IntegrationTests.EmailQueue;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class EmailQueueRepositoryTests : IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture _fixture;

    public EmailQueueRepositoryTests(PostgreSqlDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    public ValueTask InitializeAsync() => new(_fixture.ResetEmailJobsAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(EmailJobType.PasswordReset)]
    [InlineData(EmailJobType.EmailConfirmation)]
    [InlineData(EmailJobType.Invitation)]
    public async Task EnqueueAsync_PersistsPendingJobWithTypeSpecificAddress(
        EmailJobType type)
    {
        await using var context = _fixture.CreateDbContext();
        var repository = new EmailQueueRepository(context);

        var id = type switch
        {
            EmailJobType.PasswordReset =>
                await repository.EnqueuePasswordResetAsync("  recipient@example.invalid  ", TestContext.Current.CancellationToken),
            EmailJobType.EmailConfirmation =>
                await repository.EnqueueEmailConfirmationAsync("confirmation-user", TestContext.Current.CancellationToken),
            EmailJobType.Invitation =>
                await repository.EnqueueInvitationAsync("invitation-user", TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        var job = await context.EmailJobs.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == id, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(type, job.Type);
        Assert.Equal(EmailJobStatus.Pending, job.Status);
        Assert.Equal(0, job.Attempts);
        Assert.True(job.CreatedAtUtc.Kind is DateTimeKind.Utc or DateTimeKind.Unspecified);
        Assert.True(job.NextAttemptAtUtc >= job.CreatedAtUtc);

        if (type == EmailJobType.PasswordReset)
        {
            Assert.Equal("recipient@example.invalid", job.RecipientEmail);
            Assert.Null(job.UserId);
        }
        else
        {
            Assert.Null(job.RecipientEmail);
            Assert.Equal(
                type == EmailJobType.EmailConfirmation
                    ? "confirmation-user"
                    : "invitation-user",
                job.UserId);
        }
    }

    [Fact]
    public async Task ClaimNextAsync_SetsProcessingAttemptAndLease()
    {
        await using var context = _fixture.CreateDbContext();
        var repository = new EmailQueueRepository(context);
        var id = await repository.EnqueuePasswordResetAsync("claim@example.invalid", TestContext.Current.CancellationToken);
        var beforeClaim = DateTime.UtcNow;

        var claimed = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);
        var afterClaim = DateTime.UtcNow;

        Assert.NotNull(claimed);
        Assert.Equal(id, claimed!.Id);
        Assert.Equal(EmailJobStatus.Processing, claimed.Status);
        Assert.Equal(1, claimed.Attempts);
        Assert.NotEqual(Guid.Empty, claimed.LockId);
        Assert.NotNull(claimed.LockedUntilUtc);
        Assert.InRange(
            claimed.LockedUntilUtc!.Value,
            beforeClaim.AddMinutes(2),
            afterClaim.AddMinutes(2).AddSeconds(2));
    }

    [Fact]
    public async Task ClaimNextAsync_TwoWorkersCannotClaimTheSameJob()
    {
        await using (var seedContext = _fixture.CreateDbContext())
        {
            await new EmailQueueRepository(seedContext)
                .EnqueuePasswordResetAsync("parallel@example.invalid", TestContext.Current.CancellationToken);
        }

        await using var firstContext = _fixture.CreateDbContext();
        await using var secondContext = _fixture.CreateDbContext();
        var firstRepository = new EmailQueueRepository(firstContext);
        var secondRepository = new EmailQueueRepository(secondContext);

        var results = await Task.WhenAll(
            firstRepository.ClaimNextAsync(TestContext.Current.CancellationToken),
            secondRepository.ClaimNextAsync(TestContext.Current.CancellationToken));

        Assert.Single(results, job => job is not null);
        Assert.Single(results, job => job is null);
    }

    [Fact]
    public async Task ClaimNextAsync_DoesNotReclaimAnUnexpiredLease()
    {
        await using var context = _fixture.CreateDbContext();
        var repository = new EmailQueueRepository(context);
        var id = await repository.EnqueuePasswordResetAsync("leased@example.invalid", TestContext.Current.CancellationToken);

        var firstClaim = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);
        var secondClaim = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);

        Assert.Equal(id, firstClaim?.Id);
        Assert.Null(secondClaim);
    }

    [Fact]
    public async Task ClaimNextAsync_ReclaimsAnExpiredLeaseWithANewLock()
    {
        await using var context = _fixture.CreateDbContext();
        var repository = new EmailQueueRepository(context);
        var id = await repository.EnqueuePasswordResetAsync("expired@example.invalid", TestContext.Current.CancellationToken);
        var firstClaim = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(firstClaim);

        await context.EmailJobs
            .Where(job => job.Id == id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.LockedUntilUtc, DateTime.UtcNow.AddSeconds(-1)), cancellationToken: TestContext.Current.CancellationToken);

        var recovered = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(recovered);
        Assert.Equal(id, recovered!.Id);
        Assert.Equal(2, recovered.Attempts);
        Assert.NotEqual(firstClaim!.LockId, recovered.LockId);
    }

    [Fact]
    public async Task CompleteAsync_RejectsWrongLockIdWithoutChangingJob()
    {
        await using var context = _fixture.CreateDbContext();
        var repository = new EmailQueueRepository(context);
        var id = await repository.EnqueuePasswordResetAsync("wrong-lock@example.invalid", TestContext.Current.CancellationToken);
        var claimed = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(claimed);

        var result = await repository.CompleteAsync(id, Guid.NewGuid(), EmailJobStatus.Sent, TestContext.Current.CancellationToken);
        var persisted = await context.EmailJobs.AsNoTracking()
            .SingleAsync(job => job.Id == id, cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result);
        Assert.Equal(EmailJobStatus.Processing, persisted.Status);
        Assert.Equal(claimed!.LockId, persisted.LockId);
        Assert.Equal("wrong-lock@example.invalid", persisted.RecipientEmail);
    }

    [Fact]
    public async Task CompleteAsync_RejectsExpiredLock()
    {
        await using var context = _fixture.CreateDbContext();
        var repository = new EmailQueueRepository(context);
        var id = await repository.EnqueuePasswordResetAsync("expired-lock@example.invalid", TestContext.Current.CancellationToken);
        var claimed = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(claimed);

        await context.EmailJobs
            .Where(job => job.Id == id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.LockedUntilUtc, DateTime.UtcNow.AddSeconds(-1)), cancellationToken: TestContext.Current.CancellationToken);

        var result = await repository.CompleteAsync(id, claimed!.LockId!.Value, EmailJobStatus.Sent, TestContext.Current.CancellationToken);

        Assert.False(result);
        var persisted = await context.EmailJobs.AsNoTracking()
            .SingleAsync(job => job.Id == id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(EmailJobStatus.Processing, persisted.Status);
        Assert.Equal("expired-lock@example.invalid", persisted.RecipientEmail);
    }

    [Theory]
    [InlineData(EmailJobStatus.Sent)]
    [InlineData(EmailJobStatus.Skipped)]
    public async Task CompleteAsync_StoresTerminalStatusAndRemovesSensitivePayload(
        EmailJobStatus status)
    {
        await using var context = _fixture.CreateDbContext();
        var repository = new EmailQueueRepository(context);
        var id = await repository.EnqueuePasswordResetAsync("complete@example.invalid", TestContext.Current.CancellationToken);
        var claimed = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(claimed);

        var result = await repository.CompleteAsync(id, claimed!.LockId!.Value, status, TestContext.Current.CancellationToken);
        var persisted = await context.EmailJobs.AsNoTracking()
            .SingleAsync(job => job.Id == id, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result);
        Assert.Equal(status, persisted.Status);
        Assert.NotNull(persisted.ProcessedAtUtc);
        Assert.Null(persisted.LockId);
        Assert.Null(persisted.LockedUntilUtc);
        Assert.Null(persisted.RecipientEmail);
        Assert.Null(persisted.UserId);
        Assert.Null(persisted.LastError);
    }

    [Fact]
    public async Task CompleteAsync_RejectsNonTerminalStatus()
    {
        await using var context = _fixture.CreateDbContext();
        var repository = new EmailQueueRepository(context);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.CompleteAsync(Guid.NewGuid(), Guid.NewGuid(), EmailJobStatus.Pending, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 5)]
    [InlineData(3, 15)]
    public async Task FailAsync_RetryableFailuresUseExpectedBackoff(
        int attempt,
        int expectedDelayMinutes)
    {
        await using var context = _fixture.CreateDbContext();
        var repository = new EmailQueueRepository(context);
        var id = await repository.EnqueuePasswordResetAsync("retry@example.invalid", TestContext.Current.CancellationToken);
        EmailJob? claimed = null;

        for (var currentAttempt = 1; currentAttempt <= attempt; currentAttempt++)
        {
            if (currentAttempt > 1)
            {
                await context.EmailJobs
                    .Where(job => job.Id == id)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(job => job.NextAttemptAtUtc, DateTime.UtcNow.AddSeconds(-1)), cancellationToken: TestContext.Current.CancellationToken);
            }

            claimed = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);
            Assert.NotNull(claimed);

            if (currentAttempt < attempt)
            {
                Assert.True(await repository.FailAsync(id, claimed!.LockId!.Value, retryable: true, cancellationToken: TestContext.Current.CancellationToken));
            }
        }

        var beforeFailure = DateTime.UtcNow;
        Assert.True(await repository.FailAsync(id, claimed!.LockId!.Value, retryable: true, cancellationToken: TestContext.Current.CancellationToken));
        var afterFailure = DateTime.UtcNow;
        var persisted = await context.EmailJobs.AsNoTracking()
            .SingleAsync(job => job.Id == id, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(EmailJobStatus.Pending, persisted.Status);
        Assert.InRange(
            persisted.NextAttemptAtUtc,
            beforeFailure.AddMinutes(expectedDelayMinutes),
            afterFailure.AddMinutes(expectedDelayMinutes).AddSeconds(2));
        Assert.Equal("TransientFailure", persisted.LastError);
    }

    [Fact]
    public async Task FailAsync_PermanentFailureMarksFailedAndClearsPayload()
    {
        await using var context = _fixture.CreateDbContext();
        var repository = new EmailQueueRepository(context);
        var id = await repository.EnqueueInvitationAsync("permanent-user", TestContext.Current.CancellationToken);
        var claimed = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(claimed);

        Assert.True(await repository.FailAsync(id, claimed!.LockId!.Value, retryable: false, cancellationToken: TestContext.Current.CancellationToken));
        var persisted = await context.EmailJobs.AsNoTracking()
            .SingleAsync(job => job.Id == id, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(EmailJobStatus.Failed, persisted.Status);
        Assert.NotNull(persisted.ProcessedAtUtc);
        Assert.Equal("PermanentFailure", persisted.LastError);
        Assert.Null(persisted.UserId);
        Assert.Null(persisted.RecipientEmail);
        Assert.Null(persisted.LockId);
        Assert.Null(persisted.LockedUntilUtc);
    }

    [Fact]
    public async Task FailAsync_FourthAttemptIsTerminal()
    {
        await using var context = _fixture.CreateDbContext();
        var repository = new EmailQueueRepository(context);
        var id = await repository.EnqueuePasswordResetAsync("max-attempts@example.invalid", TestContext.Current.CancellationToken);
        EmailJob? claimed = null;

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            if (attempt > 1)
            {
                await context.EmailJobs
                    .Where(job => job.Id == id)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(job => job.NextAttemptAtUtc, DateTime.UtcNow.AddSeconds(-1)), cancellationToken: TestContext.Current.CancellationToken);
            }

            claimed = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);
            Assert.NotNull(claimed);
            Assert.Equal(attempt, claimed!.Attempts);

            Assert.True(await repository.FailAsync(id, claimed.LockId!.Value, retryable: true, cancellationToken: TestContext.Current.CancellationToken));
        }

        var persisted = await context.EmailJobs.AsNoTracking()
            .SingleAsync(job => job.Id == id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(EmailJobStatus.Failed, persisted.Status);
        Assert.NotNull(persisted.ProcessedAtUtc);
        Assert.Null(persisted.RecipientEmail);
    }

    [Fact]
    public async Task ClaimNextAsync_MarksExpiredExhaustedJobFailed()
    {
        await using var context = _fixture.CreateDbContext();
        var id = Guid.NewGuid();
        context.EmailJobs.Add(new EmailJob
        {
            Id = id,
            Type = EmailJobType.PasswordReset,
            Status = EmailJobStatus.Processing,
            RecipientEmail = "exhausted@example.invalid",
            Attempts = 4,
            CreatedAtUtc = DateTime.UtcNow.AddHours(-1),
            NextAttemptAtUtc = DateTime.UtcNow.AddHours(-1),
            LockedUntilUtc = DateTime.UtcNow.AddSeconds(-1),
            LockId = Guid.NewGuid()
        });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var claimed = await new EmailQueueRepository(context).ClaimNextAsync(TestContext.Current.CancellationToken);
        var persisted = await context.EmailJobs.AsNoTracking()
            .SingleAsync(job => job.Id == id, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(claimed);
        Assert.Equal(EmailJobStatus.Failed, persisted.Status);
        Assert.Equal("LockExpired", persisted.LastError);
        Assert.NotNull(persisted.ProcessedAtUtc);
        Assert.Null(persisted.LockId);
        Assert.Null(persisted.LockedUntilUtc);
        Assert.Null(persisted.RecipientEmail);
    }

    [Fact]
    public async Task ClaimNextAsync_IgnoresFutureAttemptsAndUsesQueueOrdering()
    {
        await using var context = _fixture.CreateDbContext();
        var now = DateTime.UtcNow;
        var later = new EmailJob
        {
            Id = Guid.NewGuid(),
            Type = EmailJobType.PasswordReset,
            Status = EmailJobStatus.Pending,
            RecipientEmail = "later@example.invalid",
            CreatedAtUtc = now.AddMinutes(-3),
            NextAttemptAtUtc = now.AddMinutes(-1)
        };
        var earlier = new EmailJob
        {
            Id = Guid.NewGuid(),
            Type = EmailJobType.PasswordReset,
            Status = EmailJobStatus.Pending,
            RecipientEmail = "earlier@example.invalid",
            CreatedAtUtc = now.AddMinutes(-2),
            NextAttemptAtUtc = now.AddMinutes(-2)
        };
        var future = new EmailJob
        {
            Id = Guid.NewGuid(),
            Type = EmailJobType.PasswordReset,
            Status = EmailJobStatus.Pending,
            RecipientEmail = "future@example.invalid",
            CreatedAtUtc = now.AddMinutes(-4),
            NextAttemptAtUtc = now.AddMinutes(1)
        };
        context.EmailJobs.AddRange(later, earlier, future);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var repository = new EmailQueueRepository(context);
        var first = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);
        var second = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);
        var third = await repository.ClaimNextAsync(TestContext.Current.CancellationToken);

        Assert.Equal(earlier.Id, first?.Id);
        Assert.Equal(later.Id, second?.Id);
        Assert.Null(third);
        Assert.Equal(EmailJobStatus.Pending, (await context.EmailJobs
            .AsNoTracking().SingleAsync(job => job.Id == future.Id, cancellationToken: TestContext.Current.CancellationToken)).Status);
    }
}
