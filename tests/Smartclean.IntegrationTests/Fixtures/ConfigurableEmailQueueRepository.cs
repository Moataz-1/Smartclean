using Smartclean.Application.Interfaces;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;

namespace Smartclean.IntegrationTests.Fixtures;

public sealed class ConfigurableEmailQueueRepository : IEmailQueueRepository
{
    public Func<string, CancellationToken, Task<Guid>>? PasswordResetHandler { get; init; }
    public Func<string, CancellationToken, Task<Guid>>? ConfirmationHandler { get; init; }
    public Func<string, CancellationToken, Task<Guid>>? InvitationHandler { get; init; }

    public Task<Guid> EnqueuePasswordResetAsync(
        string email,
        CancellationToken cancellationToken = default) =>
        Invoke(PasswordResetHandler, email, cancellationToken);

    public Task<Guid> EnqueueEmailConfirmationAsync(
        string userId,
        CancellationToken cancellationToken = default) =>
        Invoke(ConfirmationHandler, userId, cancellationToken);

    public Task<Guid> EnqueueInvitationAsync(
        string userId,
        CancellationToken cancellationToken = default) =>
        Invoke(InvitationHandler, userId, cancellationToken);

    public Task<EmailJob?> ClaimNextAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromException<EmailJob?>(new NotSupportedException());

    public Task<bool> CompleteAsync(
        Guid jobId,
        Guid lockId,
        EmailJobStatus status,
        CancellationToken cancellationToken = default) =>
        Task.FromException<bool>(new NotSupportedException());

    public Task<bool> FailAsync(
        Guid jobId,
        Guid lockId,
        bool retryable,
        CancellationToken cancellationToken = default) =>
        Task.FromException<bool>(new NotSupportedException());

    private static Task<Guid> Invoke(
        Func<string, CancellationToken, Task<Guid>>? handler,
        string argument,
        CancellationToken cancellationToken) =>
        handler is null
            ? Task.FromException<Guid>(new NotSupportedException())
            : handler(argument, cancellationToken);
}
