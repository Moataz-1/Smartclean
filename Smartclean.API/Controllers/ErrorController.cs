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
        /// <summary>Get a standard error message</summary>
        /// <remarks>
        /// **English**: Returns the standard response message for the supplied statusCode. This helper is not a business operation; the requested code is included in the response body and does not determine the HTTP response status.
        ///
        /// **Deutsch**: Liefert die Standardmeldung für den angegebenen statusCode. Diese Hilfsfunktion ist keine Geschäftsoperation; der angegebene Code steht im Antwortkörper und bestimmt nicht den HTTP-Antwortstatus.
        /// </remarks>
        [HttpGet]
        public IActionResult GetError(int statusCode)
        {
            return new ObjectResult(new ResponseAPI(statusCode));
        }
    }
}

