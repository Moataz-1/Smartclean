using Microsoft.AspNetCore.WebUtilities;

namespace Smartclean.API.Helper
{
    public class ResponseAPI
    {
        public ResponseAPI(int statusCode, string? message = null)
        {
            StatusCode = statusCode;
            StatusMessage = message ?? GetMessageFromStatusCode(statusCode);
        }

        private static string GetMessageFromStatusCode(int statusCode)
        {
            var reason = ReasonPhrases.GetReasonPhrase(statusCode);

            return string.IsNullOrWhiteSpace(reason)
                ? $"HTTP status {statusCode}"
                : reason;
        }

        public int StatusCode { get; set; }
        public string? StatusMessage { get; set; }
    }
}