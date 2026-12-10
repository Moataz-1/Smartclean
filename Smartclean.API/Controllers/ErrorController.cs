using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;

namespace Smartclean.API.Controllers
{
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

