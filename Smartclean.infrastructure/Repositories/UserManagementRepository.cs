using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using Smartclean.Domain.Constants;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;
using Smartclean.Application.Interfaces;
using Smartclean.Application.Services;
using Smartclean.Contracts.Sharing;
using Smartclean.infrastructure.Data;
using StackExchange.Redis;
using System.Data;

namespace Smartclean.infrastructure.Repositories
{
    public class UserManagementRepository
        : IUserManagementRepository
    {
        private readonly UserManager<AppUser> _userManager;
        private readonly AppDbContext _context;
        private readonly IEmailService _emailService;
        private readonly IConfiguration _configuration;
        private readonly IConnectionMultiplexer _redis;

        private readonly ILogger<UserManagementRepository>
            _logger;

        public UserManagementRepository(
            UserManager<AppUser> userManager,
            AppDbContext context,
            IEmailService emailService,
            IConfiguration configuration,
            IConnectionMultiplexer redis,
            ILogger<UserManagementRepository> logger)
        {
            _userManager = userManager;
            _context = context;
            _emailService = emailService;
            _configuration = configuration;
            _redis = redis;
            _logger = logger;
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
        private async Task<string> GenerateInvitationTokenAsync(
    AppUser user)
        {
            return await _userManager.GenerateUserTokenAsync(
                user,
                TokenOptions.DefaultProvider,
                InvitationConstants.TokenPurpose);
        }

        public async Task<InvitationStatus> SendInvitationAsync(
    string userId,
    string actorId)
        {
            // 1. Check administrator permissions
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

            // 2. Find invited user
            var user = await _userManager
                .FindByIdAsync(userId);

            if (user == null)
            {
                return InvitationStatus.UserNotFound;
            }

            // 3. Check target roles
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

            // 4. Check invitation state
            if (!user.IsApproved ||
                user.EmailConfirmed ||
                string.IsNullOrWhiteSpace(user.Email) ||
                await _userManager.HasPasswordAsync(user))
            {
                return InvitationStatus.NotPending;
            }

            try
            {
                // 5. Validate frontend URL
                var frontendUrl =
                    _configuration["AppSettings:FrontendBaseUrl"];

                if (!Uri.TryCreate(
                        frontendUrl,
                        UriKind.Absolute,
                        out var frontendUri) ||
                    frontendUri.Scheme != Uri.UriSchemeHttps ||
                    !string.IsNullOrEmpty(frontendUri.Query) ||
                    !string.IsNullOrEmpty(frontendUri.Fragment))
                {
                    throw new InvalidOperationException(
                        "Invalid frontend URL");
                }

                // 6. Redis cooldown
                var database = _redis.GetDatabase();

                var key = $"invitation:{user.Id}";

                var allowed = await database.StringSetAsync(
                    key,
                    "1",
                    expiry: TimeSpan.FromMinutes(
                        InvitationConstants.ResendCooldownMinutes),
                    when: When.NotExists);

                if (!allowed)
                {
                    return InvitationStatus.TooManyRequests;
                }

                // 7. Generate invitation token
                var token =
                    await GenerateInvitationTokenAsync(user);

                // 8. Build invitation link
                var encodedUserId =
                    Uri.EscapeDataString(user.Id);

                var encodedToken =
                    Uri.EscapeDataString(token);

                var invitationUrl =
                    $"{frontendUri.AbsoluteUri.TrimEnd('/')}/" +
                    $"{InvitationConstants.FrontendRoute}" +
                    $"#userId={encodedUserId}&token={encodedToken}";

                // 9. Create email
                var emailBody = InvitationEmailBody.Create(
                    user.Name,
                    invitationUrl);

                var email = new EmailDTO(
                    user.Email!,
                    _configuration["EmailSettings:From"] ?? "",
                    "Ihre Einladung zu SmartClean",
                    emailBody);

                // 10. Send invitation
                await _emailService.SendEmail(email);

                _logger.LogInformation(
                    "Invitation sent for user {UserId}",
                    user.Id);

                return InvitationStatus.Sent;
            }
            catch (Exception ex)
                when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(
                    "Invitation failed for user {UserId}. Error: {Type}",
                    user.Id,
                    ex.GetType().Name);

                return InvitationStatus.DeliveryFailed;
            }
        }
        public async Task<InvitationStatus> AcceptInvitationAsync(
    AcceptInvitationDTO dto)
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
        public async Task<UserDeletionResult> DeleteUserAsync(
    string userId,
    string actorId)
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
        public async Task<RoleAssignmentResult> AssignRoleAsync(
    string userId,
    string role,
    string actorId)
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
                    actorId,
                    userId,
                    oldRole,
                    role);

                return RoleAssignmentResult.Success;
            }
            catch (DbUpdateConcurrencyException)
            {
                return RoleAssignmentResult.ConcurrencyConflict;
            }
            catch (PostgresException ex)
                when (ex.SqlState ==
                          PostgresErrorCodes.SerializationFailure ||
                      ex.SqlState ==
                          PostgresErrorCodes.DeadlockDetected)
            {
                return RoleAssignmentResult.ConcurrencyConflict;
            }
            catch (DbUpdateException ex)
                when (ex.InnerException is PostgresException pg &&
                      (pg.SqlState ==
                           PostgresErrorCodes.SerializationFailure ||
                       pg.SqlState ==
                           PostgresErrorCodes.DeadlockDetected))
            {
                return RoleAssignmentResult.ConcurrencyConflict;
            }
        }
        private static RoleAssignmentResult GetRoleAssignmentFailure(
    IdentityResult result)
        {
            if (result.Errors.Any(error =>
                error.Code == "ConcurrencyFailure"))
            {
                return RoleAssignmentResult.ConcurrencyConflict;
            }

            return RoleAssignmentResult.Failed;
        }
    }
}
