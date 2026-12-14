using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;

namespace Smartclean.Application.Interfaces
{
    public interface IEmailQueueRepository
    {
        Task<Guid> EnqueuePasswordResetAsync(
            string email,
            CancellationToken cancellationToken = default);

        Task<Guid> EnqueueEmailConfirmationAsync(
            string userId,
            CancellationToken cancellationToken = default);

        Task<Guid> EnqueueInvitationAsync(
            string userId,
            CancellationToken cancellationToken = default);

        Task<EmailJob?> ClaimNextAsync(
            CancellationToken cancellationToken = default);

        Task<bool> CompleteAsync(
            Guid jobId,
            Guid lockId,
            EmailJobStatus status,
            CancellationToken cancellationToken = default);

        Task<bool> FailAsync(
            Guid jobId,
            Guid lockId,
            bool retryable,
            CancellationToken cancellationToken = default);
    }
}