using Smartclean.core.DTO;
using Smartclean.core.Enums;

namespace Smartclean.core.Interfaces
{
    public interface IUserManagementRepository
    {
        Task<List<UserManagementDTO>>
            GetPendingUsersAsync();

        Task<UserApprovalResult> ApproveUserAsync(
            string userId,
            string role,
            string actorId);
    }
}