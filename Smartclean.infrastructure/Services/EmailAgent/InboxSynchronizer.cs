using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MimeKit;
using Smartclean.Contracts.DTO.EmailAgent;
using Smartclean.Domain.Entities.EmailAgent;
using Smartclean.infrastructure.Data;
using System.Security.Cryptography;
using System.Text;

namespace Smartclean.infrastructure.Services.EmailAgent;

public sealed class InboxSynchronizer(AppDbContext db, IConfiguration config, AgentProtection protection, TimeProvider clock)
{
    internal const int MaxMessageBytes = 12 * 1024 * 1024;
    internal const int MaxPdfBytes = 5 * 1024 * 1024;
    internal const int MaxAttachments = 8;
    public async Task SyncAsync(CancellationToken cancellationToken)
    {
        var email = config["Gmail:Email"] ?? throw new InvalidOperationException("Gmail account not configured.");
        var password = config["Gmail:Password"] ?? throw new InvalidOperationException("Gmail credentials not configured.");
        var mailboxId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant())));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        var ct = limit.Token;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Only one replica may advance the cursor. The transaction is bounded by the timeout.
        if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(738241906) AS \"Value\"").SingleAsync(ct))
            return;
        using var client = new ImapClient { Timeout = 15000 };
        await client.ConnectAsync("imap.gmail.com", 993, SecureSocketOptions.SslOnConnect, ct);
        await client.AuthenticateAsync(email, password, ct);
        var inbox = client.Inbox;
        await inbox.OpenAsync(FolderAccess.ReadOnly, ct);
        var next = inbox.UidNext ?? throw new InvalidOperationException("UIDNEXT unavailable.");
        var cursor = await db.MailboxCheckpoints.SingleOrDefaultAsync(x => x.Id == mailboxId, ct);
        if (cursor is null)
        {
            // First successful connection intentionally excludes every pre-existing message.
            db.MailboxCheckpoints.Add(new MailboxCheckpoint
            {
                Id = mailboxId, UidValidity = inbox.UidValidity,
                LastUid = MailboxCursorLogic.InitialCheckpoint(next.Id), InitializedAtUtc = clock.GetUtcNow().UtcDateTime
            });
        }
        else
        {
            if (cursor.UidValidity != inbox.UidValidity)
                throw new InvalidOperationException("Mailbox identity changed; operator review required.");
            if (next.Id > cursor.LastUid + 1 && cursor.LastUid < uint.MaxValue)
            {
                var upper = MailboxCursorLogic.WindowEnd(cursor.LastUid, next.Id);
                var range = new UniqueIdRange(new UniqueId(checked((uint)(cursor.LastUid + 1))), new UniqueId(checked((uint)upper)));
                var uids = (await inbox.SearchAsync(SearchQuery.Uids(range), ct))
                    .Where(x => x.Id > cursor.LastUid && x.Id <= upper).OrderBy(x => x.Id).Take(5).ToArray();
                if (uids.Length == 0) cursor.LastUid = upper;
                if (uids.Length > 0)
                {
                    var summaries = await inbox.FetchAsync(uids, new FetchRequest(MessageSummaryItems.UniqueId |
                        MessageSummaryItems.Size | MessageSummaryItems.InternalDate), ct);
                    foreach (var uid in uids)
                    {
                        var summary = summaries.SingleOrDefault(x => x.UniqueId == uid);
                        // If a message disappears mid-sync, stop; do not jump over an unprocessed ID.
                        if (summary is null) break;
                        var m = new AgentMessage
                        {
                            Id = Guid.NewGuid(), MailboxId = mailboxId, UidValidity = cursor.UidValidity,
                            Uid = uid.Id, ReceivedAtUtc = summary.InternalDate?.UtcDateTime ?? clock.GetUtcNow().UtcDateTime,
                            UpdatedAtUtc = clock.GetUtcNow().UtcDateTime, Stage = AgentStage.Received
                        };
                        if (summary.Size is null || summary.Size > MaxMessageBytes)
                        {
                            m.Stage = AgentStage.Blocked;
                            m.ErrorCode = "MessageTooLarge";
                        }
                        else
                        {
                            var message = await inbox.GetMessageAsync(uid, ct);
                            Capture(m, message);
                        }
                        db.AgentMessages.Add(m);
                        cursor.LastUid = uid.Id;
                    }
                }
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private void Capture(AgentMessage entry, MimeMessage message)
    {
        var from = message.From.Mailboxes.Take(2).ToArray();
        var sender = from.Length == 1 ? from[0] : null;
        var body = IncomingEmailTextConverter.GetPlainText(message);
        if (body.Length > 96000)
        {
            entry.Stage = AgentStage.Blocked;
            entry.ErrorCode = "TextTooLarge";
        }
        entry.Header = protection.Seal(entry.Id, "header", new MailHeader(message.Subject ?? "", sender?.Address ?? ""));
        entry.Original = protection.Seal(entry.Id, "original", new OriginalMail(
            sender?.Name ?? "", sender?.Address ?? "", message.Subject ?? "", body.Length <= 96000 ? body : "", message.MessageId));
        var attachments = message.Attachments.Take(MaxAttachments + 1).ToArray();
        if (attachments.Length > MaxAttachments)
        {
            entry.Stage = AgentStage.Blocked;
            entry.ErrorCode = "TooManyAttachments";
        }
        foreach (var attachment in attachments.Take(MaxAttachments))
        {
            var a = new AgentAttachment { Id = Guid.NewGuid(), MessageId = entry.Id };
            var fileName = attachment is MimePart part ? Path.GetFileName(part.FileName ?? "Anhang") : "Anhang";
            a.Metadata = protection.Seal(a.Id, "metadata", fileName[..Math.Min(fileName.Length, 200)]);
            if (attachment is MimePart pdf && pdf.Content is not null &&
                pdf.ContentType.MimeType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase) &&
                fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                using var buffer = new MemoryStream();
                pdf.Content.DecodeTo(buffer);
                a.Size = checked((int)buffer.Length);
                var data = buffer.ToArray();
                if (data.Length <= MaxPdfBytes && data.AsSpan().StartsWith("%PDF-"u8))
                    a.Content = protection.Protect(a.Id, "content", data);
                else a.Status = "Rejected";
            }
            else a.Status = "Unsupported";
            entry.Attachments.Add(a);
        }
    }
}

public static class MailboxCursorLogic
{
    public static long InitialCheckpoint(uint nextUid) =>
        nextUid == 0 ? throw new ArgumentOutOfRangeException(nameof(nextUid)) : (long)nextUid - 1;
    public static long WindowEnd(long checkpoint, uint nextUid) =>
        Math.Min(checkpoint + 1000, InitialCheckpoint(nextUid));
}
