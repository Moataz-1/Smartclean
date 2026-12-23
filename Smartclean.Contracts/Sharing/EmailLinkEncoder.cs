using System.Net;

namespace Smartclean.Contracts.Sharing
{
    internal static class EmailLinkEncoder
    {
        public static string Encode(string url)
        {
            if (string.IsNullOrWhiteSpace(url) ||
                url.Any(char.IsControl) ||
                !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps ||
                string.IsNullOrWhiteSpace(uri.Host) ||
                !string.IsNullOrEmpty(uri.UserInfo))
            {
                throw new ArgumentException(
                    "Invalid email link.",
                    nameof(url));
            }

            return WebUtility.HtmlEncode(uri.AbsoluteUri);
        }
    }
}