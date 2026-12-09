using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Smartclean.core.DTO;
using Smartclean.core.Entities;
using Smartclean.core.Interfaces;
using Smartclean.core.Constants;
using Smartclean.core.Enums;
using Smartclean.infrastructure.Data;
using Npgsql;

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

        public async Task<CreateUserResult> CreateUserAsync(
        CreateUserDTO dto,
        string actorId)
        {
            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            // 1. Check administrator permissions
            var actorRoles =
                await GetActorRolesAsync(actorId);

            bool isSuperAdmin =
                actorRoles.Contains(AppRoles.SuperAdmin);

            bool isAdmin =
                actorRoles.Contains(AppRoles.Admin);

            if (!isSuperAdmin && !isAdmin)
            {
                return new CreateUserResult(
                    UserCreationStatus.Forbidden);
            }

            // 2. Validate requested role
            if (dto.Role != AppRoles.Admin &&
                dto.Role != AppRoles.Employee &&
                dto.Role != AppRoles.Customer)
            {
                return new CreateUserResult(
                    UserCreationStatus.InvalidRole);
            }

            // 3. Only SuperAdmin can create an Admin
            if (dto.Role == AppRoles.Admin && !isSuperAdmin)
            {
                return new CreateUserResult(
                    UserCreationStatus.Forbidden);
            }

            // 4. Validate user data
            if (string.IsNullOrWhiteSpace(dto.Name) ||
                string.IsNullOrWhiteSpace(dto.UserName) ||
                string.IsNullOrWhiteSpace(dto.Email))
            {
                return new CreateUserResult(
                    UserCreationStatus.InvalidUserData);
            }

            var email = dto.Email.Trim();
            var userName = dto.UserName.Trim();

            // 5. Check existing email and username
            if (await _userManager.FindByEmailAsync(email) != null ||
                await _userManager.FindByNameAsync(userName) != null)
            {
                return new CreateUserResult(
                    UserCreationStatus.DuplicateUser);
            }

            // 6. Create user object
            var user = new AppUser
            {
                Name = dto.Name.Trim(),
                UserName = userName,
                Email = email,
                EmailConfirmed = false,
                IsApproved = true,
                LockoutEnabled = true
            };

            try
            {
                // 7. Create user without password
                var createResult =
                    await _userManager.CreateAsync(user);

                if (!createResult.Succeeded)
                {
                    bool isDuplicate = createResult.Errors.Any(
                        error => error.Code == "DuplicateEmail" ||
                                 error.Code == "DuplicateUserName");

                    return new CreateUserResult(
                        isDuplicate
                            ? UserCreationStatus.DuplicateUser
                            : UserCreationStatus.InvalidUserData);
                }

                // 8. Assign role
                var roleResult = await _userManager
                    .AddToRoleAsync(user, dto.Role);

                if (!roleResult.Succeeded)
                {
                    return new CreateUserResult(
                        UserCreationStatus.Failed);
                }

                // 9. Commit transaction
                await transaction.CommitAsync();

                return new CreateUserResult(
                    UserCreationStatus.Success,
                    user.Id);
            }
            catch (DbUpdateException ex)
                when (ex.InnerException is PostgresException pg &&
                      pg.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return new CreateUserResult(
                    UserCreationStatus.DuplicateUser);
            }
        }
    }
}