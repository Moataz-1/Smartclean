using Microsoft.EntityFrameworkCore;
using Smartclean.Application.Interfaces;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories
{
    public class EmailQueueRepository : IEmailQueueRepository
    {
        private readonly AppDbContext _context;

        private const int MaxAttempts = 4;

        private static readonly TimeSpan LockDuration =
            TimeSpan.FromMinutes(2);

        public EmailQueueRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<Guid> EnqueuePasswordResetAsync(
            string email,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(email);

            email = email.Trim();

            if (email.Length > 256)
                throw new ArgumentException("Invalid email length.");

            return EnqueueAsync(
                EmailJobType.PasswordReset,
                email,
                null,
                cancellationToken);
        }

        public Task<Guid> EnqueueEmailConfirmationAsync(
            string userId,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(userId);

            return EnqueueAsync(
                EmailJobType.EmailConfirmation,
                null,
                userId,
                cancellationToken);
        }

        public Task<Guid> EnqueueInvitationAsync(
            string userId,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(userId);

            return EnqueueAsync(
                EmailJobType.Invitation,
                null,
                userId,
                cancellationToken);
        }

        private async Task<Guid> EnqueueAsync(
            EmailJobType type,
            string? email,
            string? userId,
            CancellationToken cancellationToken)
        {
            var now = DateTime.UtcNow;

            var job = new EmailJob
            {
                Id = Guid.NewGuid(),
                Type = type,
                Status = EmailJobStatus.Pending,
                RecipientEmail = email,
                UserId = userId,
                Attempts = 0,
                CreatedAtUtc = now,
                NextAttemptAtUtc = now
            };

            _context.EmailJobs.Add(job);

            await _context.SaveChangesAsync(cancellationToken);

            return job.Id;
        }

        public async Task<EmailJob?> ClaimNextAsync(
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;

            await RecoverExhaustedJobsAsync(
                now, cancellationToken);

            await using var transaction =
                await _context.Database
                    .BeginTransactionAsync(cancellationToken);

            var jobs = await _context.EmailJobs
                .FromSqlInterpolated($"""
                    SELECT *
                    FROM "EmailJobs"
                    WHERE "Attempts" < {MaxAttempts}
                    AND
                    (
                        (
                            "Status" = {(int)EmailJobStatus.Pending}
                            AND "NextAttemptAtUtc" <= {now}
                        )
                        OR
                        (
                            "Status" = {(int)EmailJobStatus.Processing}
                            AND "LockedUntilUtc" <= {now}
                        )
                    )
                    ORDER BY "NextAttemptAtUtc", "CreatedAtUtc", "Id"
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED
                    """)
                .AsTracking()
                .ToListAsync(cancellationToken);

            var job = jobs.SingleOrDefault();

            if (job is null)
            {
                await transaction.CommitAsync(cancellationToken);

                return null;
            }

            job.Status = EmailJobStatus.Processing;
            job.Attempts++;
            job.LockId = Guid.NewGuid();
            job.LockedUntilUtc =
                DateTime.UtcNow.Add(LockDuration);

            await _context.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            _context.Entry(job).State = EntityState.Detached;

            return job;
        }

        public async Task<bool> CompleteAsync(
            Guid jobId,
            Guid lockId,
            EmailJobStatus status,
            CancellationToken cancellationToken = default)
        {
            if (status is not
                (EmailJobStatus.Sent or EmailJobStatus.Skipped))
            {
                throw new ArgumentOutOfRangeException(nameof(status));
            }

            var now = DateTime.UtcNow;

            var affected = await OwnedJob(jobId, lockId, now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, status)
                    .SetProperty(x => x.ProcessedAtUtc, (DateTime?)now)
                    .SetProperty(x => x.LockId, (Guid?)null)
                    .SetProperty(x => x.LockedUntilUtc, (DateTime?)null)
                    .SetProperty(x => x.LastError, (string?)null)
                    .SetProperty(x => x.RecipientEmail, (string?)null)
                    .SetProperty(x => x.UserId, (string?)null),
                    cancellationToken);

            return affected == 1;
        }

        public async Task<bool> FailAsync(
            Guid jobId,
            Guid lockId,
            bool retryable,
            CancellationToken cancellationToken = default)
        {
            var attempts = await OwnedJob(
                    jobId, lockId, DateTime.UtcNow)
                .Select(x => (int?)x.Attempts)
                .SingleOrDefaultAsync(cancellationToken);

            if (attempts is null)
                return false;

            var now = DateTime.UtcNow;

            var retry = retryable &&
                        attempts.Value < MaxAttempts;

            var nextAttempt = retry
                ? now.Add(GetRetryDelay(attempts.Value))
                : now;

            var status = retry
                ? EmailJobStatus.Pending
                : EmailJobStatus.Failed;

            var error = retryable
                ? "TransientFailure"
                : "PermanentFailure";

            var affected = await OwnedJob(jobId, lockId, now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, status)
                    .SetProperty(x => x.NextAttemptAtUtc, nextAttempt)
                    .SetProperty(x => x.ProcessedAtUtc,
                        retry ? (DateTime?)null : now)
                    .SetProperty(x => x.LockId, (Guid?)null)
                    .SetProperty(x => x.LockedUntilUtc, (DateTime?)null)
                    .SetProperty(x => x.LastError, error)
                    .SetProperty(x => x.RecipientEmail,
                        x => retry ? x.RecipientEmail : null)
                    .SetProperty(x => x.UserId,
                        x => retry ? x.UserId : null),
                    cancellationToken);

            return affected == 1;
        }

        private IQueryable<EmailJob> OwnedJob(
            Guid jobId,
            Guid lockId,
            DateTime now)
        {
            return _context.EmailJobs.Where(x =>
                x.Id == jobId &&
                x.LockId == lockId &&
                x.Status == EmailJobStatus.Processing &&
                x.LockedUntilUtc > now);
        }

        private async Task RecoverExhaustedJobsAsync(
            DateTime now,
            CancellationToken cancellationToken)
        {
            await _context.EmailJobs
                .Where(x =>
                    x.Status == EmailJobStatus.Processing &&
                    x.LockedUntilUtc <= now &&
                    x.Attempts >= MaxAttempts)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, EmailJobStatus.Failed)
                    .SetProperty(x => x.ProcessedAtUtc, (DateTime?)now)
                    .SetProperty(x => x.LastError, "LockExpired")
                    .SetProperty(x => x.LockId, (Guid?)null)
                    .SetProperty(x => x.LockedUntilUtc, (DateTime?)null)
                    .SetProperty(x => x.RecipientEmail, (string?)null)
                    .SetProperty(x => x.UserId, (string?)null),
                    cancellationToken);
        }

        private static TimeSpan GetRetryDelay(int attempts)
        {
            return attempts switch
            {
                1 => TimeSpan.FromMinutes(1),
                2 => TimeSpan.FromMinutes(5),
                _ => TimeSpan.FromMinutes(15)
            };
        }
    }
}