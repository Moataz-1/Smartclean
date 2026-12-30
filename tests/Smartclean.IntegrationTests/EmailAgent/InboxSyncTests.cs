using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MimeKit;
using Smartclean.IntegrationTests.Fixtures;
using Smartclean.infrastructure.Services.EmailAgent;

namespace Smartclean.IntegrationTests.EmailAgent;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class InboxSyncTests(PostgreSqlDatabaseFixture database)
{
    [Fact]
    public async Task FirstSyncSkipsHistory_NewMessagesImportedOnce_IdentityChangeStopsSync()
    {
        var email = $"{Guid.NewGuid():N}@example.invalid";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gmail:Email"] = email, ["Gmail:Password"] = "fixture",
            ["EmailAgent:EncryptionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }).Build();
        var crypto = new AgentProtection(config);
        var mailbox = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(email)));
        var source = new FakeSource();
        var ct = CancellationToken.None;
        try
        {
            await using (var db = database.CreateDbContext())
            {
                var sync = new InboxSynchronizer(db, config, crypto, TimeProvider.System, source);
                await sync.SyncAsync(ct);
                Assert.Equal(0, source.Reads);
                Assert.Equal(100L, (await db.MailboxCheckpoints.AsNoTracking().SingleAsync(x => x.Id == mailbox, ct)).LastUid);
            }
            source.Next = 103;
            source.Available = [1, 100, 101, 102];
            await using (var db = database.CreateDbContext())
                await new InboxSynchronizer(db, config, crypto, TimeProvider.System, source).SyncAsync(ct);
            await using (var db = database.CreateDbContext())
                await new InboxSynchronizer(db, config, crypto, TimeProvider.System, source).SyncAsync(ct);
            Assert.Equal(2, source.Reads);
            await using (var db = database.CreateDbContext())
            {
                var messages = await db.AgentMessages.AsNoTracking().Where(x => x.MailboxId == mailbox).OrderBy(x => x.Uid).ToArrayAsync(ct);
                Assert.Equal(new long[] { 101, 102 }, messages.Select(x => x.Uid).ToArray());
                var original = crypto.Open<Smartclean.Contracts.DTO.EmailAgent.OriginalMail>(messages[0].Id, "original", messages[0].Original!);
                Assert.Equal("Synthetic message", original.Subject);
                Assert.DoesNotContain("Synthetic message", Encoding.UTF8.GetString(messages[0].Original!));
                Assert.Equal(2, await db.AgentAttachments.CountAsync(x => x.Message.MailboxId == mailbox, ct));
            }
            source.Validity = 2;
            await using (var db = database.CreateDbContext())
                await Assert.ThrowsAsync<InvalidOperationException>(() => new InboxSynchronizer(db, config, crypto, TimeProvider.System, source).SyncAsync(ct));
            Assert.Equal(2, source.Reads);
        }
        finally
        {
            await using var db = database.CreateDbContext();
            await db.AgentMessages.Where(x => x.MailboxId == mailbox).ExecuteDeleteAsync(ct);
            await db.MailboxCheckpoints.Where(x => x.Id == mailbox).ExecuteDeleteAsync(ct);
        }
    }

    private sealed class FakeSource : IInboxSource, IInboxSession
    {
        public uint Next { get; set; } = 101;
        public uint Validity { get; set; } = 1;
        public uint[] Available { get; set; } = [1, 100];
        public int Reads { get; private set; }
        public uint NextUid => Next;
        public uint UidValidity => Validity;
        public Task<IInboxSession> OpenAsync(string email, string password, CancellationToken cancellationToken) =>
            Task.FromResult<IInboxSession>(this);
        public Task<IReadOnlyList<uint>> SearchAsync(uint first, uint last, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<uint>>(Available.Where(x => x >= first && x <= last).ToArray());
        public Task<IReadOnlyList<InboxMessageSummary>> SummariesAsync(IReadOnlyList<uint> uids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<InboxMessageSummary>>(uids.Select(x => new InboxMessageSummary(x, 100, DateTimeOffset.UtcNow)).ToArray());
        public Task<MimeMessage> ReadAsync(uint uid, CancellationToken cancellationToken)
        {
            Reads++;
            var m = new MimeMessage { Subject = "Synthetic message" };
            m.From.Add(new MailboxAddress("Fixture", "sender@example.invalid"));
            var builder = new BodyBuilder { TextBody = "Synthetic body" };
            builder.Attachments.Add("test.pdf", "%PDF-1.4"u8.ToArray(), new ContentType("application", "pdf"));
            m.Body = builder.ToMessageBody();
            return Task.FromResult(m);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
