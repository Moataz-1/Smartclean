using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.Application.Interfaces;
using System.Security.Claims;

namespace Smartclean.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(
        AuthenticationSchemes =
            JwtBearerDefaults.AuthenticationScheme,
        Roles = AppRoles.SuperAdmin)]
    public class EmailController : ControllerBase
    {
        private readonly IEmailReceiverService
            _emailReceiverService;

        private readonly UserManager<AppUser>
            _userManager;

        public EmailController(
            IEmailReceiverService emailReceiverService,
            UserManager<AppUser> userManager)
        {
            _emailReceiverService = emailReceiverService;
            _userManager = userManager;
        }

        [HttpGet]
        public async Task<IActionResult> GetEmails()
        {
            var actorId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(actorId))
            {
                return Unauthorized();
            }

            var actor = await _userManager
                .FindByIdAsync(actorId);

            if (actor == null ||
                !actor.IsApproved ||
                !actor.EmailConfirmed ||
                !await _userManager.IsInRoleAsync(
                    actor,
                    AppRoles.SuperAdmin))
            {
                return StatusCode(403);
            }

            var result =
                await _emailReceiverService.GetEmailAsync();

            return Ok(result);
        }
    }
}
