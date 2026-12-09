using Smartclean.core.DTO;
using Smartclean.core.Enums;

namespace Smartclean.core.Interfaces
{
    public interface IUserManagementRepository
    {
        Task<List<UserManagementDTO>?>
            GetPendingUsersAsync(string actorId);

        Task<UserApprovalResult> ApproveUserAsync(
            string userId,
            string role,
            string actorId);

        Task<CreateUserResult> CreateUserAsync(
            CreateUserDTO dto,
            string actorId);
    }
}