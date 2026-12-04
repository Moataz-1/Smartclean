using MailKit;
using MailKit.Net.Imap;
using Microsoft.Extensions.Configuration;
using Smartclean.core.DTO;
using Smartclean.core.Interfaces;

namespace Smartclean.core.Services
{
    public class GmailReceiverService : IEmailReceiverService
    {
        private readonly IConfiguration _configuration;
        
        public GmailReceiverService (IConfiguration configuration)
        {
            _configuration = configuration;
        }
        public async Task<List<IncomingEmailDTO>> GetEmailAsync()
        {
            var emails = new List<IncomingEmailDTO>();
            using var client = new ImapClient();

            await client.ConnectAsync("imap.gmail.com", 993, true);

            await client.AuthenticateAsync(
                _configuration["Gmail:Email"],
                _configuration["Gmail:Password"]
                );

            var inbox = client.Inbox;
            await inbox.OpenAsync(FolderAccess.ReadOnly);

            for(int i = 0; i < inbox.Count; i++)
            {
                var msg = await inbox.GetMessageAsync(i);

                emails.Add(new IncomingEmailDTO
                {
                    From = msg.From.ToString(),
                    Subject = msg.Subject,
                    Content = msg.TextBody ?? msg.HtmlBody ?? string.Empty,
                    ReceivedAt = msg.Date.DateTime
                });
            }
            await client.DisconnectAsync(true);
            return emails;
        }
    }
}
