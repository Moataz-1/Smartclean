using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Microsoft.AspNetCore.Authorization;

namespace Smartclean.API.Controllers
{
    [AllowAnonymous]
    [Route("errors/{statusCode}")]
    [ApiController]
    public class ErrorController : ControllerBase
    {
        [HttpGet]
        public IActionResult GetError(int statusCode)
        {
            return new ObjectResult(new ResponseAPI(statusCode));
        }
    }
}

