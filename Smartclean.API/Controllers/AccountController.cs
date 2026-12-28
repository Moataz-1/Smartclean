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

        /// <summary>CSRF-Anfragetoken abrufen</summary>
        /// <remarks>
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

        /// <summary>Benutzerkonto registrieren</summary>
        /// <remarks>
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

        /// <summary>Anmelden</summary>
        /// <remarks>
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

        /// <summary>Abmelden</summary>
        /// <remarks>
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

        /// <summary>E-Mail-Adresse eines Benutzerkontos bestätigen</summary>
        /// <remarks>
        /// **Deutsch**: Bestätigt die E-Mail-Adresse eines selbst registrierten Kontos mit der E-Mail-Adresse und dem Token aus dem Bestätigungslink. Das Konto wird dabei weder freigegeben noch einer Rolle zugewiesen; die Freigabe erfolgt separat.
        /// </remarks>
        [AllowAnonymous]
        [HttpPost("avtive-Account")]
        public async Task<IActionResult> active(ActiveAcountDTO accountDTO)
        {
            var result = await _work.Auth.ActiveAccount(accountDTO);
            return result ? Ok(new ResponseAPI(200)) : BadRequest(new ResponseAPI(400));
        }

        /// <summary>E-Mail zum Zurücksetzen des Passworts anfordern</summary>
        /// <remarks>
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

        /// <summary>Passwort zurücksetzen</summary>
        /// <remarks>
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

        /// <summary>Einladung zu einem Benutzerkonto annehmen</summary>
        /// <remarks>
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