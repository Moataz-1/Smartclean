using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using MimeKit;

namespace Smartclean.infrastructure.Services.EmailAgent;

public sealed record InboxMessageSummary(uint Uid, long? Size, DateTimeOffset? InternalDate);

public interface IInboxSession : IAsyncDisposable
{
    uint UidValidity { get; }
    uint NextUid { get; }
    Task<IReadOnlyList<uint>> SearchAsync(uint first, uint last, CancellationToken cancellationToken);
    Task<IReadOnlyList<InboxMessageSummary>> SummariesAsync(IReadOnlyList<uint> uids, CancellationToken cancellationToken);
    Task<MimeMessage> ReadAsync(uint uid, CancellationToken cancellationToken);
}
public interface IInboxSource
{
    Task<IInboxSession> OpenAsync(string email, string password, CancellationToken cancellationToken);
}

public sealed class GmailInboxSource : IInboxSource
{
    public async Task<IInboxSession> OpenAsync(string email, string password, CancellationToken cancellationToken)
    {
        var client = new ImapClient { Timeout = 15000 };
        try
        {
            await client.ConnectAsync("imap.gmail.com", 993, SecureSocketOptions.SslOnConnect, cancellationToken);
            await client.AuthenticateAsync(email, password, cancellationToken);
            await client.Inbox.OpenAsync(FolderAccess.ReadOnly, cancellationToken);
            return new Session(client);
        }
        catch { client.Dispose(); throw; }
    }

    private sealed class Session(ImapClient client) : IInboxSession
    {
        public uint UidValidity => client.Inbox.UidValidity;
        public uint NextUid => client.Inbox.UidNext?.Id ?? throw new InvalidOperationException("UIDNEXT unavailable.");

        public async Task<IReadOnlyList<uint>> SearchAsync(uint first, uint last, CancellationToken cancellationToken) =>
            (await client.Inbox.SearchAsync(SearchQuery.Uids(new UniqueIdRange(new UniqueId(first), new UniqueId(last))),
                cancellationToken)).Select(x => x.Id).ToArray();

        public async Task<IReadOnlyList<InboxMessageSummary>> SummariesAsync(IReadOnlyList<uint> uids, CancellationToken cancellationToken) =>
            (await client.Inbox.FetchAsync(uids.Select(uid => new UniqueId(uid)).ToArray(), new FetchRequest(
                MessageSummaryItems.UniqueId | MessageSummaryItems.Size | MessageSummaryItems.InternalDate),
                cancellationToken)).Select(s => new InboxMessageSummary(s.UniqueId.Id, s.Size, s.InternalDate)).ToArray();

        public Task<MimeMessage> ReadAsync(uint uid, CancellationToken cancellationToken) =>
            client.Inbox.GetMessageAsync(new UniqueId(uid), cancellationToken);

        public ValueTask DisposeAsync()
        {
            client.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
