namespace Smartclean.Domain.Enums
{
    public enum InvitationStatus
    {
        Sent,
        Accepted,
        Forbidden,
        UserNotFound,
        NotPending,
        TooManyRequests,
        DeliveryFailed,
        InvalidInvitation,
        InvalidPassword,
        Failed,
        Queued
    }
}