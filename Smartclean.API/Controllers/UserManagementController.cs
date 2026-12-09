using AutoMapper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.core.Constants;
using Smartclean.core.DTO;
using Smartclean.core.Enums;
using Smartclean.core.Interfaces;
using System.Security.Claims;

namespace Smartclean.API.Controllers
{
    [Authorize(
    AuthenticationSchemes =
        JwtBearerDefaults.AuthenticationScheme,
    Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
    public class UserManagementController : BaseController
    {
        public UserManagementController(
            IUnitOfWork work,
            IMapper mapper)
            : base(work, mapper)
        {
        }

        [HttpGet("pending-users")]
        public async Task<IActionResult> GetPendingUsers()
        {
            var actorId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(actorId))
            {
                return Unauthorized();
            }

            var users = await _work.UserManagement
                .GetPendingUsersAsync(actorId);

            if (users == null)
            {
                return StatusCode(403, new ResponseAPI(
                    403,
                    "Access denied"));
            }

            return Ok(users);
        }

        [HttpPost("approve/{userId}")]
        public async Task<IActionResult> ApproveUser(
            string userId,
            ApproveUserDTO dto)
        {
            var actorId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(actorId))
            {
                return Unauthorized();
            }

            var result = await _work.UserManagement
                .ApproveUserAsync(
                    userId,
                    dto.Role,
                    actorId);

            return result switch
            {
                UserApprovalResult.Success =>
                    Ok(new ResponseAPI(
                        200,
                        "User approved successfully")),

                UserApprovalResult.UserNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "User not found")),

                UserApprovalResult.EmailNotConfirmed =>
                    BadRequest(new ResponseAPI(
                        400,
                        "Email is not confirmed")),

                UserApprovalResult.AlreadyApproved =>
                    Conflict(new ResponseAPI(
                        409,
                        "User is already approved")),

                UserApprovalResult.RoleAlreadyAssigned =>
                    Conflict(new ResponseAPI(
                        409,
                        "User already has a role")),

                UserApprovalResult.InvalidRole =>
                    BadRequest(new ResponseAPI(
                        400,
                        "Invalid role")),

                UserApprovalResult.Forbidden =>
                    StatusCode(403, new ResponseAPI(
                        403,
                        "Access denied")),

                _ => StatusCode(500, new ResponseAPI(
                    500,
                    "User approval failed"))
            };
        }

        [HttpPost("create-user")]
        public async Task<IActionResult> CreateUser(
            CreateUserDTO dto)
        {
            var actorId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(actorId))
            {
                return Unauthorized();
            }

            var result = await _work.UserManagement
                .CreateUserAsync(dto, actorId);

            if (result.Status == UserCreationStatus.Success &&
            result.UserId != null)
            {
                var invitationResult =
                    await _work.UserManagement.SendInvitationAsync(
                        result.UserId,
                        actorId);

                return StatusCode(201, new
                {
                    statusCode = 201,
                    statusMessage = "User created successfully",
                    userId = result.UserId,
                    invitationPending = true,

                    invitationSent =
                        invitationResult == InvitationStatus.Sent,

                    invitationStatus =
                        invitationResult.ToString()
                });
            }

            return result.Status switch
            {
                UserCreationStatus.Forbidden =>
                    StatusCode(403, new ResponseAPI(
                        403,
                        "Access denied")),

                UserCreationStatus.InvalidRole =>
                    BadRequest(new ResponseAPI(
                        400,
                        "Invalid role")),

                UserCreationStatus.InvalidUserData =>
                    BadRequest(new ResponseAPI(
                        400,
                        "Invalid user data")),

                UserCreationStatus.DuplicateUser =>
                    Conflict(new ResponseAPI(
                        409,
                        "Email or username already exists")),

                _ => StatusCode(500, new ResponseAPI(
                    500,
                    "User creation failed"))
            };
        }
        [HttpPost("resend-invitation/{userId}")]
        public async Task<IActionResult> ResendInvitation(
    string userId)
        {
            var actorId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(actorId))
            {
                return Unauthorized();
            }

            var result = await _work.UserManagement
                .SendInvitationAsync(userId, actorId);

            return result switch
            {
                InvitationStatus.Sent =>
                    Ok(new ResponseAPI(
                        200,
                        "Invitation sent successfully")),

                InvitationStatus.Forbidden =>
                    StatusCode(403, new ResponseAPI(
                        403,
                        "Access denied")),

                InvitationStatus.UserNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "User not found")),

                InvitationStatus.NotPending =>
                    Conflict(new ResponseAPI(
                        409,
                        "User is not awaiting invitation")),

                InvitationStatus.TooManyRequests =>
                    StatusCode(429, new ResponseAPI(
                        429,
                        "Please try again later")),

                InvitationStatus.DeliveryFailed =>
                    StatusCode(503, new ResponseAPI(
                        503,
                        "Invitation could not be sent")),

                _ => StatusCode(500, new ResponseAPI(
                    500,
                    "Invitation failed"))
            };
        }
        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpDelete("delete-user/{userId}")]
        public async Task<IActionResult> DeleteUser(
    string userId)
        {
            var actorId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(actorId))
            {
                return Unauthorized();
            }

            var result = await _work.UserManagement
                .DeleteUserAsync(userId, actorId);

            return result switch
            {
                UserDeletionResult.Success =>
                    Ok(new ResponseAPI(
                        200,
                        "User deleted successfully")),

                UserDeletionResult.Forbidden =>
                    StatusCode(403, new ResponseAPI(
                        403,
                        "Access denied")),

                UserDeletionResult.InvalidUserId =>
                    BadRequest(new ResponseAPI(
                        400,
                        "Invalid user ID")),

                UserDeletionResult.UserNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "User not found")),

                UserDeletionResult.SelfDeletionForbidden =>
                    StatusCode(403, new ResponseAPI(
                        403,
                        "You cannot delete your own account")),

                UserDeletionResult.ProtectedAccount =>
                    StatusCode(403, new ResponseAPI(
                        403,
                        "SuperAdmin accounts cannot be deleted")),

                UserDeletionResult.HasRelatedData =>
                    Conflict(new ResponseAPI(
                        409,
                        "User has related data")),

                UserDeletionResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "User was modified. Please try again")),

                _ => StatusCode(500, new ResponseAPI(
                    500,
                    "User deletion failed"))
            };
        }
        [HttpPut("assign-role/{userId}")]
        public async Task<IActionResult> AssignRole(
    string userId,
    AssignRoleDTO dto)
        {
            var actorId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(actorId))
            {
                return Unauthorized();
            }

            var result = await _work.UserManagement
                .AssignRoleAsync(
                    userId,
                    dto.Role,
                    actorId);

            return result switch
            {
                RoleAssignmentResult.Success =>
                    Ok(new ResponseAPI(
                        200,
                        "User role updated successfully")),

                RoleAssignmentResult.Unchanged =>
                    Ok(new ResponseAPI(
                        200,
                        "User already has this role")),

                RoleAssignmentResult.Forbidden =>
                    StatusCode(403, new ResponseAPI(
                        403,
                        "Access denied")),

                RoleAssignmentResult.InvalidUserId =>
                    BadRequest(new ResponseAPI(
                        400,
                        "Invalid user ID")),

                RoleAssignmentResult.InvalidRole =>
                    BadRequest(new ResponseAPI(
                        400,
                        "Invalid role")),

                RoleAssignmentResult.UserNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "User not found")),

                RoleAssignmentResult.SelfModificationForbidden =>
                    StatusCode(403, new ResponseAPI(
                        403,
                        "You cannot change your own role")),

                RoleAssignmentResult.ProtectedAccount =>
                    StatusCode(403, new ResponseAPI(
                        403,
                        "SuperAdmin accounts cannot be modified")),

                RoleAssignmentResult.UserNotActive =>
                    Conflict(new ResponseAPI(
                        409,
                        "User account is not activated")),

                RoleAssignmentResult.InvalidCurrentRoles =>
                    Conflict(new ResponseAPI(
                        409,
                        "Invalid current role configuration")),

                RoleAssignmentResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "User was modified. Please try again")),

                _ => StatusCode(500, new ResponseAPI(
                    500,
                    "Role assignment failed"))
            };
        }
    }
}