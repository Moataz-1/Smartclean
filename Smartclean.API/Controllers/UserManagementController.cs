using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.core.Constants;
using Smartclean.core.DTO;
using Smartclean.core.Enums;
using Smartclean.core.Interfaces;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;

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

            return result.Status switch
            {
                UserCreationStatus.Success =>
                    StatusCode(201, new
                    {
                        statusCode = 201,
                        statusMessage = "User created successfully",
                        userId = result.UserId,
                        invitationPending = true
                    }),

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
    }
}