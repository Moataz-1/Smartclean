using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Smartclean.core.Interfaces;

namespace Smartclean.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class EmailController : ControllerBase
    {
        private readonly IEmailReceiverService _emailReceiverService;

        public EmailController(IEmailReceiverService emailReceiverService)
        {
            _emailReceiverService = emailReceiverService;
        }

        [HttpGet]
        public async Task<IActionResult> GetEmails()
        {
            var result = await _emailReceiverService.GetEmailAsync();
            return Ok(result);
        }
    }
}
