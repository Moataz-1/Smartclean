using AutoMapper;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Smartclean.API.Helper;
using Smartclean.Application.Interfaces;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Enums;

namespace Smartclean.API.Controllers
{

    public class AccountController : BaseController
    {
        public AccountController(IUnitOfWork work, IMapper mapper) : base(work, mapper)
        {
        }

        /// <summary>Get a CSRF token</summary>
        /// <remarks>
        /// **English**: Retrieves a request token and sets the corresponding antiforgery cookie. Call before sending a POST, PUT or DELETE request; send the token in the X-CSRF-TOKEN header and retrieve a fresh one after login or logout.
        ///
        /// **Deutsch**: Ruft ein Anfragetoken ab und setzt das zugehörige Antiforgery-Cookie. Vor einer POST-, PUT- oder DELETE-Anfrage aufrufen, das Token im Header X-CSRF-TOKEN mitsenden und nach der An- oder Abmeldung ein neues abrufen.
        /// </remarks>
        [AllowAnonymous]
        [HttpGet("csrf-token")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult GetCsrfToken(
        [FromServices] IAntiforgery antiforgery)
        {
            var tokens = antiforgery.GetAndStoreTokens(
                HttpContext);

            return Ok(new
            {
                csrfToken = tokens.RequestToken
            });
        }

        /// <summary>Register an account</summary>
        /// <remarks>
        /// **English**: Creates a new account and queues an email confirmation message. The user must confirm the email address and then be approved by an administrator before login.
        ///
        /// **Deutsch**: Erstellt ein neues Benutzerkonto und stellt eine Bestätigungs-E-Mail in die Versandwarteschlange. Vor der Anmeldung muss die E-Mail-Adresse bestätigt und das Konto anschließend freigegeben werden.
        /// </remarks>
        [AllowAnonymous]
        [HttpPost("Register")]
        [EnableRateLimiting(RateLimitPolicies.Register)]
        public async Task<IActionResult> Register(RegisterDTO registerDTO)
        {
            var result = await _work.Auth.RegisterAsync(registerDTO);
            if (result == "Registration successful")
            {
                return Ok(new ResponseAPI(200, result));
            }
            return BadRequest(new ResponseAPI(400, result));
        }

        /// <summary>Log in</summary>
        /// <remarks>
        /// **English**: Authenticates an eligible account with email and password. On success, the API sets the authentication cookie; use this when the user submits the login form.
        ///
        /// **Deutsch**: Meldet ein freigegebenes Konto mit E-Mail-Adresse und Passwort an. Bei Erfolg setzt die API das Authentifizierungs-Cookie. Beim Absenden des Anmeldeformulars verwenden.
        /// </remarks>
        [AllowAnonymous]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        [HttpPost("login")]
        [EnableRateLimiting(RateLimitPolicies.Login)]
        public async Task<IActionResult> login(LoginDTO loginDTO)
        {
            var result = await _work.Auth.LoginAsync(loginDTO);

            if (!result.Success || string.IsNullOrWhiteSpace(result.Token))
            {
                return BadRequest(
                    new ResponseAPI(400, result.ErrorMessage)
                );
            }

            Response.Cookies.Append(
            AuthenticationConstants.CookieName,
                result.Token,
            AuthCookieHelper.CreateLoginOptions());

            return Ok(new ResponseAPI(200));
        }

        /// <summary>Log out</summary>
        /// <remarks>
        /// **English**: Ends the current login by invalidating the security stamp and removing the authentication cookie. Call when the user chooses to sign out.
        ///
        /// **Deutsch**: Beendet die aktuelle Anmeldung, indem der Sicherheitsstempel ungültig gemacht und das Authentifizierungs-Cookie entfernt wird. Beim Abmelden aufrufen.
        /// </remarks>
        [Authorize]
        [HttpPost("logout")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Logout()
        {
            var userId = CurrentUserId;

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Unauthorized();
            }

            var result = await _work.Auth.LogoutAsync(userId);

            if (!result)
            {
                return StatusCode(503, new ResponseAPI(
                    503,
                    "Logout could not be completed."));
            }

            Response.Cookies.Delete(
                AuthenticationConstants.CookieName,
                AuthCookieHelper.CreateOptions());

            return Ok(new ResponseAPI(
                200,
                "Logout successful"));
        }

        /// <summary>Confirm a registered account email</summary>
        /// <remarks>
        /// **English**: Confirms the email address of a self-registered account using the email and token from the confirmation link. This does not approve the account or assign a role; approval is a separate step.
        ///
        /// **Deutsch**: Bestätigt die E-Mail-Adresse eines selbst registrierten Kontos mit der E-Mail-Adresse und dem Token aus dem Bestätigungslink. Das Konto wird dabei weder freigegeben noch einer Rolle zugewiesen; die Freigabe erfolgt separat.
        /// </remarks>
        [AllowAnonymous]
        [HttpPost("avtive-Account")]
        public async Task<IActionResult> active(ActiveAcountDTO accountDTO)
        {
            var result = await _work.Auth.ActiveAccount(accountDTO);
            return result ? Ok(new ResponseAPI(200)) : BadRequest(new ResponseAPI(400));
        }

        /// <summary>Request a password reset email</summary>
        /// <remarks>
        /// **English**: Requests a password reset email. The response is intentionally the same for eligible and unknown accounts; it does not confirm that an email was sent or that the account exists.
        ///
        /// **Deutsch**: Fordert eine E-Mail zum Zurücksetzen des Passworts an. Die Antwort ist absichtlich bei berechtigten und unbekannten Konten gleich; sie bestätigt weder den Versand noch die Existenz des Kontos.
        /// </remarks>
        [AllowAnonymous]
        [HttpPost("send-email-forget-password")]
        [EnableRateLimiting(RateLimitPolicies.ForgotPassword)]
        public async Task<IActionResult> forget(ForgotPasswordDTO dto)
        {
            await _work.Auth
                .SendEmailForForgetPassword(dto.Email);

            return Ok(new ResponseAPI(
                200,
                "If an eligible account exists, " +
                "a password reset email will be sent."));
        }

        /// <summary>Reset a password</summary>
        /// <remarks>
        /// **English**: Sets a new password using the email address and valid token from the password reset link. Send the new password and its confirmation in the request body.
        ///
        /// **Deutsch**: Setzt ein neues Passwort mit der E-Mail-Adresse und einem gültigen Token aus dem Link zum Zurücksetzen des Passworts. Neues Passwort und Passwortbestätigung im Anfragekörper senden.
        /// </remarks>
        [AllowAnonymous]
        [HttpPost("reset-password")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        [EnableRateLimiting(RateLimitPolicies.ResetPassword)]
        public async Task<IActionResult> ResetPassword(ResetPasswordDTO dto)
        {
            var result = await _work.Auth.ResetPasswort(dto);

            if (!result)
            {
                return BadRequest(new ResponseAPI(
                    400,
                    "Password reset failed. " +
                    "Check your password requirements or " +
                    "request a new reset link."));
            }

            return Ok(new ResponseAPI(
                200,
                "Password reset successful"));
        }

        /// <summary>Accept an account invitation</summary>
        /// <remarks>
        /// **English**: Activates an account created by an administrator. Submit the userId and token from the invitation link, together with the new password and its confirmation. This differs from confirming a self-registered account's email.
        ///
        /// **Deutsch**: Aktiviert ein von einem Administrator erstelltes Konto. userId und Token aus dem Einladungslink zusammen mit neuem Passwort und Passwortbestätigung senden. Dies unterscheidet sich von der E-Mail-Bestätigung eines selbst registrierten Kontos.
        /// </remarks>
        [AllowAnonymous]
        [HttpPost("accept-invitation")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        [EnableRateLimiting(RateLimitPolicies.AcceptInvitation)]
        public async Task<IActionResult> AcceptInvitation(AcceptInvitationDTO dto)
        {
            var result = await _work.UserManagement
                .AcceptInvitationAsync(dto);

            return result switch
            {
                InvitationStatus.Accepted =>
                    Ok(new ResponseAPI(
                        200,
                        "Account activated successfully")),

                InvitationStatus.InvalidInvitation =>
                    BadRequest(new ResponseAPI(
                        400,
                        "Invalid or expired invitation")),

                InvitationStatus.InvalidPassword =>
                    BadRequest(new ResponseAPI(
                        400,
                        "Password does not meet the requirements")),

                _ => StatusCode(500, new ResponseAPI(
                    500,
                   "Account activation failed"))
            };
        }
    }
}