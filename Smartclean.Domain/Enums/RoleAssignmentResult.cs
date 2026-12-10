namespace Smartclean.Domain.Enums
{
    public enum RoleAssignmentResult
    {
        Success,
        Unchanged,
        Forbidden,
        InvalidUserId,
        InvalidRole,
        UserNotFound,
        SelfModificationForbidden,
        ProtectedAccount,
        UserNotActive,
        InvalidCurrentRoles,
        ConcurrencyConflict,
        Failed
    }
}
