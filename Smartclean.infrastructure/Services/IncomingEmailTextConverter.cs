using MimeKit;
using MimeKit.Text;

namespace Smartclean.infrastructure.Services
{
    public static class IncomingEmailTextConverter
    {
        public static string GetPlainText(MimeMessage message)
        {
            ArgumentNullException.ThrowIfNull(message);

            var plainText = message.TextBody;

            if (!string.IsNullOrWhiteSpace(plainText))
            {
                return plainText;
            }

            var htmlBody = message.HtmlBody;

            if (string.IsNullOrWhiteSpace(htmlBody))
            {
                return string.Empty;
            }

            var converter = new HtmlToText();

            return converter.Convert(htmlBody);
        }
    }
}