
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;
using Smartclean.Application.Services;
using Smartclean.Contracts.DTO;

namespace Smartclean.infrastructure.Services
{
    public class EmailService : IEmailService
    {
        private readonly IConfiguration _configuration;

        public EmailService(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public async Task SendEmail(
            EmailDTO emailDTO,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(emailDTO);

            var host = GetRequiredSetting("EmailSettings:smtp");
            var from = GetRequiredSetting("EmailSettings:From");
            var username = GetRequiredSetting("EmailSettings:userName");
            var password = GetRequiredSetting("EmailSettings:Password");

            if (!int.TryParse(
                GetRequiredSetting("EmailSettings:Port"),
                out var port) || port is < 1 or > 65535)
            {
                throw new InvalidOperationException(
                    "Invalid SMTP port.");
            }

            var message = new MimeMessage();

            message.From.Add(
                new MailboxAddress("Smartclean", from));

            message.To.Add(
                MailboxAddress.Parse(emailDTO.To));

            message.Subject = emailDTO.Subject;
            if (!string.IsNullOrWhiteSpace(emailDTO.InReplyTo) &&
                !emailDTO.InReplyTo.Contains('\r') && !emailDTO.InReplyTo.Contains('\n'))
                message.InReplyTo = emailDTO.InReplyTo;

            if (emailDTO.AttachmentBytes is { Length: > 0 } pdf &&
                !string.IsNullOrWhiteSpace(emailDTO.AttachmentName))
            {
                var body = new BodyBuilder { HtmlBody = emailDTO.Content };
                body.Attachments.Add(emailDTO.AttachmentName, pdf, new ContentType("application", "pdf"));
                message.Body = body.ToMessageBody();
            }
            else
            {
                message.Body = new TextPart(emailDTO.IsPlainText ? "plain" : "html") { Text = emailDTO.Content };
            }

            using var timeout =
                CancellationTokenSource
                    .CreateLinkedTokenSource(cancellationToken);

            timeout.CancelAfter(TimeSpan.FromSeconds(40));

            using var smtp = new SmtpClient();

            smtp.Timeout = 15000;

            var security = port == 465
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.StartTls;

            await smtp.ConnectAsync(
                host,
                port,
                security,
                timeout.Token);

            await smtp.AuthenticateAsync(
                username,
                password,
                timeout.Token);

            await smtp.SendAsync(
                message,
                timeout.Token);

            // SMTP has accepted the message.
            // A disconnect failure must not trigger another send.
            try
            {
                if (smtp.IsConnected)
                {
                    using var disconnectTimeout =
                        new CancellationTokenSource(
                            TimeSpan.FromSeconds(2));

                    await smtp.DisconnectAsync(
                        true,
                        disconnectTimeout.Token);
                }
            }
            catch (Exception)
            {
                // Best-effort disconnect after successful send.
            }
        }

        private string GetRequiredSetting(string key)
        {
            var value = _configuration[key];

            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException(
                    $"Missing configuration: {key}");
            }

            return value;
        }
    }
}
