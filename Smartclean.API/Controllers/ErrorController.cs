using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;

namespace Smartclean.API.Controllers
{
    [AllowAnonymous]
    [Route("errors/{statusCode}")]
    [ApiController]
    public class ErrorController : ControllerBase
    {
        /// <summary>Standardfehlermeldung abrufen</summary>
        /// <remarks>
        /// **Deutsch**: Liefert die Standardmeldung für den angegebenen statusCode. Diese Hilfsfunktion ist keine Geschäftsoperation; der angegebene Code steht im Antwortkörper und bestimmt nicht den HTTP-Antwortstatus.
        /// </remarks>
        [HttpGet]
        public IActionResult GetError(int statusCode)
        {
            return new ObjectResult(new ResponseAPI(statusCode));
        }
    }
}

