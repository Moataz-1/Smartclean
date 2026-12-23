using MailKit;
using MailKit.Net.Imap;
using Microsoft.Extensions.Configuration;
using Smartclean.Application.Interfaces;
using Smartclean.Contracts.DTO;
using Smartclean.infrastructure.Services;

namespace Smartclean.Application.Services
{
    public class GmailReceiverService : IEmailReceiverService
    {
        private readonly IConfiguration _configuration;

        public GmailReceiverService(IConfiguration configuration)
        {
            _configuration = configuration;
        }
        public async Task<List<IncomingEmailDTO>> GetEmailAsync()
        {
            var emailAddress = _configuration["Gmail:Email"];
            if (string.IsNullOrWhiteSpace(emailAddress))
            {
                throw new InvalidOperationException(
                    "Required configuration 'Gmail:Email' was not found or is empty.");
            }

            var password = _configuration["Gmail:Password"];
            if (string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException(
                    "Required configuration 'Gmail:Password' was not found or is empty.");
            }

            var emails = new List<IncomingEmailDTO>();
            using var client = new ImapClient();
            client.Timeout = 30000;

            await client.ConnectAsync("imap.gmail.com", 993, true);

            await client.AuthenticateAsync(emailAddress, password);

            var inbox = client.Inbox;
            await inbox.OpenAsync(FolderAccess.ReadOnly);

            var firstIndex = Math.Max(0, inbox.Count - 10);

            for (int i = inbox.Count - 1; i >= firstIndex; i--)
            {
                var msg = await inbox.GetMessageAsync(i);

                emails.Add(new IncomingEmailDTO
                {
                    From = msg.From.ToString(),
                    Subject = msg.Subject ?? string.Empty,
                    Content = IncomingEmailTextConverter.GetPlainText(msg),
                    ReceivedAt = msg.Date.DateTime
                });
            }
            await client.DisconnectAsync(true);
            return emails;
        }
    }
}

