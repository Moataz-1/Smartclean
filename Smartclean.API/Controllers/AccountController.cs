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

        [AllowAnonymous]
        [HttpPost("avtive-Account")]
        public async Task<IActionResult> active(ActiveAcountDTO accountDTO)
        {
            var result = await _work.Auth.ActiveAccount(accountDTO);
            return result ? Ok(new ResponseAPI(200)) : BadRequest(new ResponseAPI(400));
        }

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