namespace Smartclean.core.Enums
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
        Failed
    }
}