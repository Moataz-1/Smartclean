namespace Smartclean.Domain.Enums
{
    public enum UserApprovalResult
    {
        Success,
        UserNotFound,
        EmailNotConfirmed,
        AlreadyApproved,
        RoleAlreadyAssigned,
        InvalidRole,
        Forbidden,
        Failed,
        ConcurrencyConflict
    }
}