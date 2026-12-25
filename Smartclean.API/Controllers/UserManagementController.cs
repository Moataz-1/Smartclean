using AutoMapper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Application.Interfaces;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Enums;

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

        /// <summary>List pending users</summary>
        /// <remarks>
        /// **English**: Returns the accounts awaiting approval that the current administrator is allowed to manage. Use this to populate the pending registration list.
        ///
        /// **Deutsch**: Liefert die noch nicht freigegebenen Konten, die der aktuelle Administrator verwalten darf. Zum Anzeigen der Liste offener Registrierungen verwenden.
        /// </remarks>
        [HttpGet("pending-users")]
        public async Task<IActionResult> GetPendingUsers()
        {
            var actorId = CurrentUserId;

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

        /// <summary>Approve a registered account</summary>
        /// <remarks>
        /// **English**: Approves an existing registered user and assigns the selected role. Use after the user has confirmed the email address; userId is the account identifier, not a company membership ID.
        ///
        /// **Deutsch**: Gibt ein bereits registriertes Konto frei und weist die ausgewählte Rolle zu. Nach der E-Mail-Bestätigung verwenden; userId ist die Konto-ID und nicht die ID einer Unternehmenszuordnung.
        /// </remarks>
        [HttpPost("approve/{userId}")]
        public async Task<IActionResult> ApproveUser(
            string userId,
            ApproveUserDTO dto)
        {
            var actorId = CurrentUserId;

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

                UserApprovalResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "User was modified. Please try again")),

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

        /// <summary>Create and invite a user</summary>
        /// <remarks>
        /// **English**: Creates an account with the chosen role and queues an invitation email so the user can set a password. The returned invitation status indicates queuing, not confirmed email delivery.
        ///
        /// **Deutsch**: Erstellt ein Konto mit der ausgewählten Rolle und stellt eine Einladungs-E-Mail in die Versandwarteschlange, damit der Benutzer ein Passwort festlegen kann. Der Einladungsstatus zeigt die Einreihung an, nicht die bestätigte Zustellung.
        /// </remarks>
        [HttpPost("create-user")]
        public async Task<IActionResult> CreateUser(
            CreateUserDTO dto)
        {
            var actorId = CurrentUserId;

            if (string.IsNullOrWhiteSpace(actorId))
            {
                return Unauthorized();
            }

            var result = await _work.UserManagement
                .CreateUserAsync(dto, actorId);

            if (result.Status == UserCreationStatus.Success &&
                    result.UserId != null)
            {
                return StatusCode(201, new
                {
                    statusCode = 201,
                    statusMessage = "User created successfully",
                    userId = result.UserId,
                    invitationPending = true,
                    invitationSent = false,
                    invitationQueued = true,
                    invitationStatus = InvitationStatus.Queued.ToString()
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
        /// <summary>Resend a pending invitation</summary>
        /// <remarks>
        /// **English**: Queues another invitation email for an existing account that is still awaiting activation. Use the userId returned when creating the user. HTTP 202 means queued, not delivered; repeated requests may be rate limited.
        ///
        /// **Deutsch**: Stellt eine weitere Einladungs-E-Mail für ein vorhandenes Konto bereit, dessen Aktivierung noch aussteht. Die beim Erstellen zurückgegebene userId verwenden. HTTP 202 bedeutet Warteschlange, nicht Zustellung; Wiederholungen können begrenzt werden.
        /// </remarks>
        [HttpPost("resend-invitation/{userId}")]
        public async Task<IActionResult> ResendInvitation(
                string userId)
        {
            var actorId = CurrentUserId;

            if (string.IsNullOrWhiteSpace(actorId))
            {
                return Unauthorized();
            }

            var result = await _work.UserManagement
                .SendInvitationAsync(userId, actorId);

            return result switch
            {
                InvitationStatus.Queued =>
                StatusCode(202, new ResponseAPI(
                    202,
                "Invitation queued successfully")),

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
                        "Invitation could not be queued")),

                _ => StatusCode(500, new ResponseAPI(
                    500,
                    "Invitation failed"))
            };
        }

        /// <summary>Delete a user account</summary>
        /// <remarks>
        /// **English**: Deletes the specified account when permitted. Use for an account that should be removed, not for unassigning a customer from a company or location. Protected accounts and users with blocking related data cannot be deleted.
        ///
        /// **Deutsch**: Löscht das angegebene Konto, sofern zulässig. Verwenden, wenn das Konto entfernt werden soll, nicht zum Aufheben einer Unternehmens- oder Standortzuordnung. Geschützte Konten und Konten mit blockierenden verknüpften Daten können nicht gelöscht werden.
        /// </remarks>
        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpDelete("delete-user/{userId}")]
        public async Task<IActionResult> DeleteUser(
    string userId)
        {
            var actorId = CurrentUserId;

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
        /// <summary>Change a user's role</summary>
        /// <remarks>
        /// **English**: Changes the role of an existing activated user while keeping a single role per account. Use to correct or change the user's role; requesting the current role leaves it unchanged.
        ///
        /// **Deutsch**: Ändert die Rolle eines vorhandenen aktivierten Benutzers, wobei jedes Konto genau eine Rolle behält. Zum Korrigieren oder Ändern der Rolle verwenden; bei Angabe der aktuellen Rolle bleibt diese unverändert.
        /// </remarks>
        [HttpPut("assign-role/{userId}")]
        public async Task<IActionResult> AssignRole(
    string userId,
    AssignRoleDTO dto)
        {
            var actorId = CurrentUserId;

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
