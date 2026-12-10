using Smartclean.Contracts.DTO;
using Smartclean.Domain.Enums;

namespace Smartclean.Application.Interfaces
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

        Task<InvitationStatus> SendInvitationAsync(
            string userId,
            string actorId);

        Task<InvitationStatus> AcceptInvitationAsync(
            AcceptInvitationDTO dto);
        Task<UserDeletionResult> DeleteUserAsync(
            string userId,
            string actorId);
        Task<RoleAssignmentResult> AssignRoleAsync(
            string userId,
            string role,
            string actorId);
    }
}
