using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Smartclean.core.DTO;
using Smartclean.core.Entities;
using Smartclean.core.Interfaces;
using Smartclean.core.Constants;
using Smartclean.core.Enums;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories
{
    public class UserManagementRepository
        : IUserManagementRepository
    {
        private readonly UserManager<AppUser> _userManager;
        private readonly AppDbContext _context;

        public UserManagementRepository(
            UserManager<AppUser> userManager,
            AppDbContext context)
        {
            _userManager = userManager;
            _context = context;
        }

        private async Task<IList<string>> GetActorRolesAsync(string actorId)
        {
            var actor = await _userManager
                .FindByIdAsync(actorId);

            if (actor == null ||
                !actor.IsApproved ||
                !actor.EmailConfirmed)
            {
                return Array.Empty<string>();
            }

            return await _userManager.GetRolesAsync(actor);
        }

        public async Task<List<UserManagementDTO>?> GetPendingUsersAsync(string actorId)
        {
            var actorRoles =
                await GetActorRolesAsync(actorId);

            if (!actorRoles.Contains(AppRoles.SuperAdmin) &&
                !actorRoles.Contains(AppRoles.Admin))
            {
                return null;
            }

            return await _userManager.Users
                .AsNoTracking()
                .Where(user =>
                    user.EmailConfirmed &&
                    !user.IsApproved)
                .OrderBy(user => user.UserName)
                .Select(user => new UserManagementDTO
                {
                    Id = user.Id,
                    Name = user.Name,
                    UserName = user.UserName,
                    Email = user.Email,
                    EmailConfirmed = user.EmailConfirmed,
                    IsApproved = user.IsApproved
                })
                .ToListAsync();
        }

        public async Task<UserApprovalResult> ApproveUserAsync(
        string userId,
        string role,
        string actorId)
        {
            // 1. Start transaction
            await using var transaction = await _context.Database
                .BeginTransactionAsync();

            var actorRoles = await GetActorRolesAsync(actorId);


            bool isSuperAdmin =
                actorRoles.Contains(AppRoles.SuperAdmin);

            bool isAdmin =
                actorRoles.Contains(AppRoles.Admin);

            if (!isSuperAdmin && !isAdmin)
            {
                return UserApprovalResult.Forbidden;
            }

            if (role != AppRoles.Admin &&
                role != AppRoles.Employee &&
                role != AppRoles.Customer)
            {
                return UserApprovalResult.InvalidRole;
            }

            if (role == AppRoles.Admin && !isSuperAdmin)
            {
                return UserApprovalResult.Forbidden;
            }

            if (actorId == userId)
            {
                return UserApprovalResult.Forbidden;
            }

            var user = await _userManager.FindByIdAsync(userId);

            if (user == null)
            {
                return UserApprovalResult.UserNotFound;
            }

            if (!user.EmailConfirmed)
            {
                return UserApprovalResult.EmailNotConfirmed;
            }

            if (user.IsApproved)
            {
                return UserApprovalResult.AlreadyApproved;
            }

            var existingRoles =
                await _userManager.GetRolesAsync(user);

            if (existingRoles.Count > 0)
            {
                return UserApprovalResult.RoleAlreadyAssigned;
            }

            var roleResult = await _userManager
                .AddToRoleAsync(user, role);

            if (!roleResult.Succeeded)
            {
                return UserApprovalResult.Failed;
            }

            user.IsApproved = true;

            var updateResult = await _userManager
                .UpdateAsync(user);

            if (!updateResult.Succeeded)
            {
                return UserApprovalResult.Failed;
            }

            await transaction.CommitAsync();

            return UserApprovalResult.Success;
        }
    }
}