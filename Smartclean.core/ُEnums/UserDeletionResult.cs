namespace Smartclean.core.Enums
{
    public enum UserDeletionResult
    {
        Success,
        Forbidden,
        InvalidUserId,
        UserNotFound,
        SelfDeletionForbidden,
        ProtectedAccount,
        HasRelatedData,
        ConcurrencyConflict,
        Failed
    }
}