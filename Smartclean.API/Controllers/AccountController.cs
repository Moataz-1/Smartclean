using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Enums;
using Smartclean.Application.Interfaces;

namespace Smartclean.API.Controllers
{

    public class AccountController : BaseController
    {
        public AccountController(IUnitOfWork work, IMapper mapper) : base(work, mapper)
        {
        }
        [HttpPost("Register")]
        public async Task<IActionResult> Register(RegisterDTO registerDTO)
        {
            var result = await _work.Auth.RegisterAsync(registerDTO);
            if (result == "Registration successful")
            {
                return Ok(new ResponseAPI(200, result));
            }
            return BadRequest(new ResponseAPI(400, result));
        }

        [HttpPost("login")]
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
                "token",
                result.Token,
                new CookieOptions
                {
                    Secure = true,
                    HttpOnly = true,
                    Domain = "localhost",
                    Expires = DateTime.UtcNow.AddHours(1),
                    IsEssential = true,
                    SameSite = SameSiteMode.Strict
                }
            );

            return Ok(new ResponseAPI(200));
        }

        [HttpPost("avtive-Account")]
        public async Task<IActionResult> active(ActiveAcountDTO accountDTO)
        {
            var result = await _work.Auth.ActiveAccount(accountDTO);
            return result ? Ok(new ResponseAPI(200)) : BadRequest(new ResponseAPI(400));
        }

        [HttpGet("send-email-forget-password")]
        public async Task<IActionResult> forget(string email)
        {
            var result = await _work.Auth.SendEmailForForgetPassword(email);
            return result ? Ok(new ResponseAPI(200)) : BadRequest(new ResponseAPI(400));
        }

        [AllowAnonymous]
        [HttpPost("accept-invitation")]
        [ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> AcceptInvitation(
    AcceptInvitationDTO dto)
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

