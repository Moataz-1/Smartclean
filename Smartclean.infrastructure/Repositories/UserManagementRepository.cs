using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Smartclean.Application.Interfaces;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Data;
using StackExchange.Redis;
using System.Data;

namespace Smartclean.infrastructure.Repositories
{
    public class UserManagementRepository : IUserManagementRepository
    {
        private readonly UserManager<AppUser> _userManager;

        private readonly AppDbContext _context;

        private readonly IEmailQueueRepository _emailQueue;

        private readonly IConnectionMultiplexer _redis;

        private readonly ILogger<UserManagementRepository> _logger;

        public UserManagementRepository(
            UserManager<AppUser> userManager,
            AppDbContext context,
            IEmailQueueRepository emailQueue,
            IConnectionMultiplexer redis,
            ILogger<UserManagementRepository> logger)
        {
            _userManager = userManager;
            _context = context;
            _emailQueue = emailQueue;
            _redis = redis;
            _logger = logger;
        }

        private async Task<IList<string>> GetActorRolesAsync(string actorId)
        {
            if (string.IsNullOrWhiteSpace(actorId))
            {
                return Array.Empty<string>();
            }

            var actor = await _userManager.FindByIdAsync(actorId);

            if (actor == null ||
                !actor.IsApproved ||
                !actor.EmailConfirmed ||
                !await _userManager.HasPasswordAsync(actor))
            {
                return Array.Empty<string>();
            }

            var roles = await _userManager.GetRolesAsync(actor);

            if (roles.Count != 1)
            {
                return Array.Empty<string>();
            }

            if (roles[0] != AppRoles.SuperAdmin &&
                roles[0] != AppRoles.Admin)
            {
                return Array.Empty<string>();
            }

            return roles;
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
            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable);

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

                var roleResult =
                    await _userManager.AddToRoleAsync(user, role);

                if (!roleResult.Succeeded)
                {
                    return GetUserApprovalFailure(roleResult);
                }

                user.IsApproved = true;

                var updateResult =
                    await _userManager.UpdateAsync(user);

                if (!updateResult.Succeeded)
                {
                    return GetUserApprovalFailure(updateResult);
                }

                await transaction.CommitAsync();

                return UserApprovalResult.Success;
            }
            catch (Exception ex) when (IsUserRoleConflict(ex))
            {
                return UserApprovalResult.ConcurrencyConflict;
            }
        }

        public async Task<CreateUserResult> CreateUserAsync(CreateUserDTO dto, string actorId)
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

                // 9. Queue invitation
                await _emailQueue.EnqueueInvitationAsync(user.Id);

                // 10. Commit transaction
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

        public async Task<InvitationStatus> SendInvitationAsync(string userId, string actorId)
        {
            var actorRoles =
                await GetActorRolesAsync(actorId);

            bool isSuperAdmin =
                actorRoles.Contains(AppRoles.SuperAdmin);

            bool isAdmin =
                actorRoles.Contains(AppRoles.Admin);

            if (!isSuperAdmin && !isAdmin)
            {
                return InvitationStatus.Forbidden;
            }

            var user = await _userManager.FindByIdAsync(userId);

            if (user is null)
            {
                return InvitationStatus.UserNotFound;
            }

            var targetRoles =
                await _userManager.GetRolesAsync(user);

            if (targetRoles.Contains(AppRoles.SuperAdmin))
            {
                return InvitationStatus.Forbidden;
            }

            if (targetRoles.Contains(AppRoles.Admin) &&
                !isSuperAdmin)
            {
                return InvitationStatus.Forbidden;
            }

            if (targetRoles.Count != 1 ||
                !targetRoles.Any(role =>
                    role == AppRoles.Admin ||
                    role == AppRoles.Employee ||
                    role == AppRoles.Customer))
            {
                return InvitationStatus.NotPending;
            }

            if (!user.IsApproved ||
                user.EmailConfirmed ||
                string.IsNullOrWhiteSpace(user.Email) ||
                await _userManager.HasPasswordAsync(user))
            {
                return InvitationStatus.NotPending;
            }

            try
            {
                var database = _redis.GetDatabase();

                var key = $"invitation:{user.Id}";
                var enqueue = await RedisCooldownEnqueue.TryEnqueueAsync(
                    _context,
                    database,
                    key,
                    TimeSpan.FromMinutes(
                        InvitationConstants.ResendCooldownMinutes),
                    () => _emailQueue.EnqueueInvitationAsync(user.Id),
                    _logger);

                if (!enqueue.Reserved)
                {
                    return InvitationStatus.TooManyRequests;
                }

                var jobId = enqueue.JobId;

                _logger.LogInformation(
                    "Invitation queued. JobId: {JobId}",
                    jobId);

                return InvitationStatus.Queued;
            }
            catch (Exception ex)
                when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(
                    "Invitation could not be queued. ErrorType: {ErrorType}",
                    ex.GetType().Name);

                return InvitationStatus.DeliveryFailed;
            }
        }

        public async Task<InvitationStatus> AcceptInvitationAsync(AcceptInvitationDTO dto)
        {
            if (string.IsNullOrWhiteSpace(dto.UserId) ||
                string.IsNullOrWhiteSpace(dto.Token))
            {
                return InvitationStatus.InvalidInvitation;
            }

            if (string.IsNullOrWhiteSpace(dto.Password) ||
                dto.Password.Length < 8 ||
                dto.Password.Length > 128 ||
                dto.Password != dto.ConfirmPassword)
            {
                return InvitationStatus.InvalidPassword;
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            // 1. Find invited user
            var user = await _userManager
                .FindByIdAsync(dto.UserId);

            // 2. Validate invitation state
            if (user == null ||
                !user.IsApproved ||
                user.EmailConfirmed ||
                await _userManager.HasPasswordAsync(user))
            {
                return InvitationStatus.InvalidInvitation;
            }

            // 3. Validate assigned role
            var roles = await _userManager.GetRolesAsync(user);

            if (roles.Count != 1 ||
                !roles.Any(role =>
                    role == AppRoles.Admin ||
                    role == AppRoles.Employee ||
                    role == AppRoles.Customer))
            {
                return InvitationStatus.InvalidInvitation;
            }

            // 4. Validate invitation token
            var tokenValid =
                await _userManager.VerifyUserTokenAsync(
                    user,
                    TokenOptions.DefaultProvider,
                    InvitationConstants.TokenPurpose,
                    dto.Token);

            if (!tokenValid)
            {
                return InvitationStatus.InvalidInvitation;
            }

            // 5. Set password
            var passwordResult =
                await _userManager.AddPasswordAsync(
                    user,
                    dto.Password);

            if (!passwordResult.Succeeded)
            {
                if (passwordResult.Errors.Any(
                    error => error.Code.StartsWith(
                        "Password",
                        StringComparison.Ordinal)))
                {
                    return InvitationStatus.InvalidPassword;
                }

                return InvitationStatus.Failed;
            }

            // 6. Confirm email and clear lockout state
            user.EmailConfirmed = true;
            user.AccessFailedCount = 0;
            user.LockoutEnd = null;

            // 7. Save changes
            var updateResult =
                await _userManager.UpdateAsync(user);

            if (!updateResult.Succeeded)
            {
                return InvitationStatus.Failed;
            }

            // 8. Commit transaction
            await transaction.CommitAsync();

            _logger.LogInformation(
                "Invitation accepted for user {UserId}",
                user.Id);

            return InvitationStatus.Accepted;
        }

        public async Task<UserDeletionResult> DeleteUserAsync(string userId, string actorId)
        {
            // 1. Check administrator permissions
            var actorRoles =
                await GetActorRolesAsync(actorId);

            if (!actorRoles.Contains(AppRoles.SuperAdmin))
            {
                return UserDeletionResult.Forbidden;
            }

            // 2. Validate target user ID
            if (string.IsNullOrWhiteSpace(userId))
            {
                return UserDeletionResult.InvalidUserId;
            }

            // 3. Prevent self-deletion
            if (userId == actorId)
            {
                return UserDeletionResult
                    .SelfDeletionForbidden;
            }

            // 4. Find target user
            var user = await _userManager
                .FindByIdAsync(userId);

            if (user == null)
            {
                return UserDeletionResult.UserNotFound;
            }

            // 5. Protect SuperAdmin accounts
            var targetRoles =
                await _userManager.GetRolesAsync(user);

            if (targetRoles.Contains(AppRoles.SuperAdmin))
            {
                return UserDeletionResult.ProtectedAccount;
            }

            // 6. Check related business data
            var hasAddress = await _context.Addresses
                .AnyAsync(address =>
                    address.AppUserId == user.Id);

            if (hasAddress)
            {
                return UserDeletionResult.HasRelatedData;
            }

            try
            {
                // 7. Delete user through ASP.NET Identity
                var deleteResult = await _userManager
                    .DeleteAsync(user);

                if (!deleteResult.Succeeded)
                {
                    if (deleteResult.Errors.Any(error =>
                        error.Code == "ConcurrencyFailure"))
                    {
                        return UserDeletionResult
                            .ConcurrencyConflict;
                    }

                    _logger.LogWarning(
                        "User deletion failed. Actor: {ActorId}, Target: {UserId}",
                        actorId,
                        userId);

                    return UserDeletionResult.Failed;
                }

                // 8. Log successful deletion
                _logger.LogInformation(
                    "User deleted. Actor: {ActorId}, Target: {UserId}",
                    actorId,
                    userId);

                return UserDeletionResult.Success;
            }
            catch (DbUpdateConcurrencyException)
            {
                return UserDeletionResult.ConcurrencyConflict;
            }
            catch (DbUpdateException ex)
                when (ex.InnerException is PostgresException pg &&
                      pg.SqlState ==
                      PostgresErrorCodes.ForeignKeyViolation)
            {
                _logger.LogWarning(
                    "User deletion blocked by related data. User: {UserId}",
                    userId);

                return UserDeletionResult.HasRelatedData;
            }
        }

        public async Task<RoleAssignmentResult> AssignRoleAsync(string userId, string role, string actorId)
        {
            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable);

                // 1. Check administrator permissions
                var actorRoles =
                    await GetActorRolesAsync(actorId);

                bool isSuperAdmin =
                    actorRoles.Contains(AppRoles.SuperAdmin);

                bool isAdmin =
                    actorRoles.Contains(AppRoles.Admin);

                if (actorRoles.Count != 1 ||
                    (!isSuperAdmin && !isAdmin))
                {
                    return RoleAssignmentResult.Forbidden;
                }

                // 2. Validate target user ID
                if (string.IsNullOrWhiteSpace(userId))
                {
                    return RoleAssignmentResult.InvalidUserId;
                }

                // 3. Validate requested role
                if (role != AppRoles.Admin &&
                    role != AppRoles.Employee &&
                    role != AppRoles.Customer)
                {
                    return RoleAssignmentResult.InvalidRole;
                }

                // 4. Only SuperAdmin can assign Admin
                if (role == AppRoles.Admin && !isSuperAdmin)
                {
                    return RoleAssignmentResult.Forbidden;
                }

                // 5. Prevent self-modification
                if (userId == actorId)
                {
                    return RoleAssignmentResult
                        .SelfModificationForbidden;
                }

                // 6. Find target user
                var user = await _userManager
                    .FindByIdAsync(userId);

                if (user == null)
                {
                    return RoleAssignmentResult.UserNotFound;
                }

                // 7. Get current roles
                var currentRoles =
                    await _userManager.GetRolesAsync(user);

                // 8. Protect SuperAdmin
                if (currentRoles.Contains(AppRoles.SuperAdmin))
                {
                    return RoleAssignmentResult.ProtectedAccount;
                }

                // 9. Protect Admin accounts
                if (currentRoles.Contains(AppRoles.Admin) &&
                    !isSuperAdmin)
                {
                    return RoleAssignmentResult.Forbidden;
                }

                // 10. Check account activation
                if (!user.IsApproved ||
                    !user.EmailConfirmed ||
                    !await _userManager.HasPasswordAsync(user))
                {
                    return RoleAssignmentResult.UserNotActive;
                }

                // 11. Validate current role
                if (currentRoles.Count != 1 ||
                    !currentRoles.Any(currentRole =>
                        currentRole == AppRoles.Admin ||
                        currentRole == AppRoles.Employee ||
                        currentRole == AppRoles.Customer))
                {
                    return RoleAssignmentResult.InvalidCurrentRoles;
                }

                var oldRole = currentRoles[0];

                // 12. No changes required
                if (oldRole == role)
                {
                    return RoleAssignmentResult.Unchanged;
                }

                // 13. Remove previous role
                var removeResult =
                    await _userManager.RemoveFromRoleAsync(
                        user,
                        oldRole);

                if (!removeResult.Succeeded)
                {
                    return GetRoleAssignmentFailure(removeResult);
                }

                // 14. Assign new role
                var addResult =
                    await _userManager.AddToRoleAsync(
                        user,
                        role);

                if (!addResult.Succeeded)
                {
                    return GetRoleAssignmentFailure(addResult);
                }

                // 15. Invalidate previous authentication state
                var stampResult =
                    await _userManager.UpdateSecurityStampAsync(
                        user);

                if (!stampResult.Succeeded)
                {
                    return GetRoleAssignmentFailure(stampResult);
                }

                // 16. Commit all changes
                await transaction.CommitAsync();

                // 17. Log successful role change
                _logger.LogInformation(
                    "User role changed. Actor: {ActorId}, " +
                    "Target: {UserId}, OldRole: {OldRole}, " +
                    "NewRole: {NewRole}",
                    actorId, userId, oldRole, role);

                return RoleAssignmentResult.Success;
            }
            catch (Exception ex) when (IsUserRoleConflict(ex))
            {
                return RoleAssignmentResult.ConcurrencyConflict;
            }
        }

        private static RoleAssignmentResult GetRoleAssignmentFailure(IdentityResult result)
        {
            if (result.Errors.Any(error =>
                error.Code == "ConcurrencyFailure"))
            {
                return RoleAssignmentResult.ConcurrencyConflict;
            }

            return RoleAssignmentResult.Failed;
        }
        private static UserApprovalResult GetUserApprovalFailure(IdentityResult result)
        {
            if (result.Errors.Any(error =>
                error.Code == "ConcurrencyFailure" ||
                error.Code == "UserAlreadyInRole"))
            {
                return UserApprovalResult.ConcurrencyConflict;
            }

            return UserApprovalResult.Failed;
        }

        private static bool IsUserRoleConflict(Exception exception)
        {
            for (Exception? current = exception;
                 current != null;
                 current = current.InnerException)
            {
                if (current is DbUpdateConcurrencyException)
                {
                    return true;
                }

                if (current is PostgresException pg)
                {
                    if (pg.SqlState ==
                            PostgresErrorCodes.SerializationFailure ||
                        pg.SqlState ==
                            PostgresErrorCodes.DeadlockDetected)
                    {
                        return true;
                    }

                    if (pg.SqlState ==
                            PostgresErrorCodes.UniqueViolation &&
                        (pg.ConstraintName is
                            "IX_AspNetUserRoles_UserId" or
                            "PK_AspNetUserRoles"))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}