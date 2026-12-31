using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MimeKit;
using Smartclean.Application.Interfaces.EmailAgent;
using Smartclean.Application.Services;
using Smartclean.Contracts.DTO;
using Smartclean.Contracts.DTO.EmailAgent;
using Smartclean.Domain.Entities.EmailAgent;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Services.EmailAgent;

public sealed class AgentWorkflow(AppDbContext db, AgentProtection protection, ILocalPdfExtractor extractor,
    IEmailAnalysisProvider provider, IEmailService mailer, IConfiguration config, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private MailListItem Item(AgentMessage m)
    {
        var header = m.Header is null ? null : protection.Open<MailHeader>(m.Id, "header", m.Header);
        return new(m.Id, m.ReceivedAtUtc, m.Stage, m.Category, m.Priority, m.ExplicitDueDate, m.ReplyRequired, m.IsRead,
            m.Revision, header?.Subject, header?.Sender);
    }

    public async Task<MailPage> ListAsync(int page, int size, AgentStage? stage, MailCategory? category, bool? unread, CancellationToken ct)
    {
        var query = db.AgentMessages.AsNoTracking();
        if (stage.HasValue) query = query.Where(x => x.Stage == stage);
        if (category.HasValue) query = query.Where(x => x.Category == category);
        if (unread.HasValue) query = query.Where(x => x.IsRead != unread);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.ReceivedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * size).Take(size)
            .Select(m => new AgentMessage { Id = m.Id, MailboxId = m.MailboxId, ReceivedAtUtc = m.ReceivedAtUtc,
                Stage = m.Stage, Category = m.Category, Priority = m.Priority, ExplicitDueDate = m.ExplicitDueDate,
                ReplyRequired = m.ReplyRequired, IsRead = m.IsRead, Revision = m.Revision, Header = m.Header }).ToArrayAsync(ct);
        return new(page, size, count, rows.Select(Item).ToArray());
    }

    public async Task<MailDetail?> GetAsync(Guid id, CancellationToken ct)
    {
        var m = await db.AgentMessages.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (m is null) return null;
        var rows = await db.AgentAttachments.AsNoTracking().Where(x => x.MessageId == id)
            .Select(x => new { x.Id, x.Metadata, x.Size, x.Status }).ToArrayAsync(ct);
        return new(Item(m),
            m.Original is null ? null : protection.Open<OriginalMail>(id, "original", m.Original),
            rows.Select(a => new AttachmentInfo(a.Id, protection.Open<string>(a.Id, "metadata", a.Metadata), a.Size, a.Status)).ToArray(),
            m.Preview is null ? null : protection.Open<PreparedMail>(id, "preview", m.Preview).Text,
            m.Result is null ? null : protection.Open<MailAnalysis>(id, "result", m.Result),
            m.Draft is null ? null : protection.Open<DraftMail>(id, "draft", m.Draft),
            m.ErrorCode, m.SentAtUtc, m.ReviewedBy, m.SentBy);
    }

    public async Task<(string Name, byte[] Content)?> DownloadAsync(Guid id, Guid attachmentId, CancellationToken ct)
    {
        if (!config.GetValue<bool>("EmailAgent:AttachmentDownloadsEnabled")) return null;
        var a = await db.AgentAttachments.AsNoTracking().SingleOrDefaultAsync(x => x.MessageId == id &&
            x.Id == attachmentId && x.Content != null, ct);
        if (a?.Content is null) return null;
        var bytes = protection.Unprotect(a.Id, "content", a.Content);
        if (!await extractor.ScanAsync(bytes, ct)) return null;
        return ($"Anhang-{a.Id:N}.pdf", bytes);
    }

    public async Task<MailDashboard> DashboardAsync(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(Now, TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")));
        var soon = today.AddDays(3);
        var stats = await db.AgentMessages.AsNoTracking().GroupBy(_ => 1).Select(g => new MailDashboard(
            g.Count(x => !x.IsRead),
            g.Count(x => x.Stage == AgentStage.ReviewRequired),
            g.Count(x => x.Stage == AgentStage.Queued || x.Stage == AgentStage.Analyzing || x.Stage == AgentStage.Received || x.Stage == AgentStage.Preparing),
            g.Count(x => x.Stage == AgentStage.AnalysisFailed || x.Stage == AgentStage.Blocked || x.Stage == AgentStage.DeliveryUnknown),
            g.Count(x => x.Stage != AgentStage.Sent && x.ExplicitDueDate < today),
            g.Count(x => x.Stage != AgentStage.Sent && x.ExplicitDueDate >= today && x.ExplicitDueDate <= soon))).SingleOrDefaultAsync(ct);
        return stats ?? new(0, 0, 0, 0, 0, 0);
    }

    public Task<int> MarkReadAsync(Guid id, CancellationToken ct) =>
        db.AgentMessages.Where(x => x.Id == id && !x.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsRead, true), ct);

    public async Task<bool> ApproveAsync(Guid id, ApproveMailInput input, string actor, CancellationToken ct)
    {
        if (!input.ConfirmExternalProcessing || !config.GetValue<bool>("EmailAgent:CloudEnabled") ||
            PrivacyPreview.ContainsObviousSensitiveData(input.ReviewText) || string.IsNullOrWhiteSpace(input.ReviewText) ||
            input.ReviewText.Length > 24000) return false;
        var encrypted = protection.Seal(id, "approved", input.ReviewText);
        var now = Now;
        return await db.AgentMessages.Where(x => x.Id == id && x.Revision == input.Revision &&
                (x.Stage == AgentStage.ReviewRequired || x.Stage == AgentStage.AnalysisFailed) && x.Preview != null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Stage, AgentStage.Queued)
                .SetProperty(x => x.ApprovedInput, encrypted).SetProperty(x => x.ReviewedBy, actor)
                .SetProperty(x => x.Revision, x => x.Revision + 1).SetProperty(x => x.UpdatedAtUtc, now)
                .SetProperty(x => x.ErrorCode, (string?)null), ct) == 1;
    }

    public async Task<bool> ReprepareAsync(Guid id, int revision, CancellationToken ct)
    {
        var now = Now;
        return await db.AgentMessages.Where(x => x.Id == id && x.Revision == revision && x.Original != null &&
            (x.Stage == AgentStage.ReviewRequired || x.Stage == AgentStage.AnalysisFailed))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Stage, AgentStage.Received)
                .SetProperty(x => x.Preview, (byte[]?)null).SetProperty(x => x.ApprovedInput, (byte[]?)null)
                .SetProperty(x => x.ReviewedBy, (string?)null).SetProperty(x => x.ErrorCode, (string?)null)
                .SetProperty(x => x.Revision, x => x.Revision + 1).SetProperty(x => x.UpdatedAtUtc, now), ct) == 1;
    }

    public async Task<bool> EditDraftAsync(Guid id, ReviseDraftInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Subject) || string.IsNullOrWhiteSpace(input.Text) ||
            input.Subject.Length > 250 || input.Text.Length > 10000 || input.Subject.Contains('\r') || input.Subject.Contains('\n'))
            return false;
        var encrypted = protection.Seal(id, "draft", new DraftMail(input.Subject, input.Text));
        return await db.AgentMessages.Where(x => x.Id == id && x.Stage == AgentStage.Analyzed && x.Revision == input.Revision)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Draft, encrypted)
                .SetProperty(x => x.Revision, x => x.Revision + 1), ct) == 1;
    }

    public async Task<bool> SendAsync(Guid id, SendMailInput input, string actor, CancellationToken ct)
    {
        if (!input.ConfirmSend || !config.GetValue<bool>("EmailAgent:SendingEnabled")) return false;
        var m = await db.AgentMessages.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.Stage == AgentStage.Analyzed &&
            x.Revision == input.Revision, ct);
        if (m is null || m.Draft is null || m.Original is null) return false;
        var original = protection.Open<OriginalMail>(id, "original", m.Original);
        var draft = protection.Open<DraftMail>(id, "draft", m.Draft);
        var from = config["EmailSettings:From"];
        if (!MailboxAddress.TryParse(original.SenderAddress, out var address) || address is null ||
            !string.Equals(address.Address, input.Recipient, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(from) || !string.Equals(from, config["Gmail:Email"], StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(draft.Subject) || string.IsNullOrWhiteSpace(draft.Text) ||
            draft.Subject.Contains('\r') || draft.Subject.Contains('\n') ||
            draft.Subject.Contains("[SC_", StringComparison.Ordinal) || draft.Text.Contains("[SC_", StringComparison.Ordinal)) return false;
        // Durable compare-and-set claim before SMTP. Never automatically retry an ambiguous delivery.
        var claimed = await db.AgentMessages.Where(x => x.Id == id && x.Stage == AgentStage.Analyzed && x.Revision == input.Revision)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Stage, AgentStage.Sending).SetProperty(x => x.SentBy, actor)
                .SetProperty(x => x.Revision, x => x.Revision + 1).SetProperty(x => x.UpdatedAtUtc, Now), ct);
        if (claimed != 1) return false;
        try
        {
            await mailer.SendEmail(new EmailDTO(address.Address, from, draft.Subject, draft.Text)
            {
                IsPlainText = true, InReplyTo = original.MessageId
            }, ct);
        }
        catch (Exception)
        {
            await FinishSendAsync(id, false);
            return false;
        }
        await FinishSendAsync(id, true);
        return true;
    }

    private async Task FinishSendAsync(Guid id, bool sent)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var now = Now;
        await db.AgentMessages.Where(x => x.Id == id && x.Stage == AgentStage.Sending)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Stage, sent ? AgentStage.Sent : AgentStage.DeliveryUnknown)
                .SetProperty(x => x.SentAtUtc, sent ? now : (DateTime?)null)
                .SetProperty(x => x.ErrorCode, sent ? null : "DeliveryUnknown")
                .SetProperty(x => x.Revision, x => x.Revision + 1).SetProperty(x => x.UpdatedAtUtc, now), limit.Token);
    }

    public Task<int> DeleteAsync(Guid id, int revision, CancellationToken ct) =>
        db.AgentMessages.Where(x => x.Id == id && x.Revision == revision &&
            x.Stage != AgentStage.Sending && x.Stage != AgentStage.Analyzing && x.Stage != AgentStage.Preparing)
            .ExecuteDeleteAsync(ct);

    public async Task RecoverAsync(CancellationToken ct)
    {
        var cutoff = Now.AddMinutes(-15);
        var now = Now;
        await db.AgentMessages.Where(x => x.Stage == AgentStage.Preparing && x.UpdatedAtUtc < cutoff)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Stage, AgentStage.Received).SetProperty(x => x.Revision, x => x.Revision + 1)
                .SetProperty(x => x.UpdatedAtUtc, now), ct);
        await db.AgentMessages.Where(x => x.Stage == AgentStage.Analyzing && x.UpdatedAtUtc < cutoff)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Stage, AgentStage.AnalysisFailed).SetProperty(x => x.Revision, x => x.Revision + 1)
                .SetProperty(x => x.ErrorCode, "InterruptedAnalysis").SetProperty(x => x.UpdatedAtUtc, now), ct);
        await db.AgentMessages.Where(x => x.Stage == AgentStage.Sending && x.UpdatedAtUtc < cutoff)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Stage, AgentStage.DeliveryUnknown).SetProperty(x => x.Revision, x => x.Revision + 1)
                .SetProperty(x => x.ErrorCode, "DeliveryUnknown").SetProperty(x => x.UpdatedAtUtc, now), ct);
    }

    public async Task PrepareOneAsync(CancellationToken ct)
    {
        var id = await ClaimAsync(AgentStage.Received, AgentStage.Preparing, ct);
        if (!id.HasValue) return;
        try
        {
            var m = await db.AgentMessages.Include(x => x.Attachments).SingleAsync(x => x.Id == id, ct);
            if (m.Original is null) throw new InvalidDataException("Original not available.");
            var original = protection.Open<OriginalMail>(m.Id, "original", m.Original);
            var texts = new List<string>();
            var incomplete = false;
            foreach (var a in m.Attachments)
            {
                if (a.Content is null) { incomplete = true; continue; }
                try
                {
                    var bytes = protection.Unprotect(a.Id, "content", a.Content);
                    if (!string.IsNullOrWhiteSpace(config["EmailAgent:PdfScannerPath"]) && !await extractor.ScanAsync(bytes, ct))
                    {
                        a.Status = "ScanRejected";
                        incomplete = true;
                        continue;
                    }
                    texts.Add(await extractor.ExtractAsync(bytes, ct));
                    a.Status = "Extracted";
                }
                catch (Exception) when (!ct.IsCancellationRequested)
                {
                    incomplete = true;
                    a.Status = "ExtractionFailed";
                }
            }
            var preview = PrivacyPreview.Create(original, texts, incomplete);
            m.Preview = protection.Seal(m.Id, "preview", preview);
            m.Stage = AgentStage.ReviewRequired;
            m.ErrorCode = incomplete || preview.Incomplete ? "IncompleteDocumentReview" : null;
            m.UpdatedAtUtc = Now;
            m.Revision++;
            await db.SaveChangesAsync(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            db.ChangeTracker.Clear();
            await FailAsync(id.Value, AgentStage.Preparing, "PreparationFailed", ct);
        }
        finally { db.ChangeTracker.Clear(); }
    }

    public async Task AnalyzeOneAsync(CancellationToken ct)
    {
        if (!config.GetValue<bool>("EmailAgent:CloudEnabled")) return;
        var id = await ClaimAsync(AgentStage.Queued, AgentStage.Analyzing, ct);
        if (!id.HasValue) return;
        try
        {
            var m = await db.AgentMessages.SingleAsync(x => x.Id == id, ct);
            if (m.ApprovedInput is null || m.Preview is null || string.IsNullOrWhiteSpace(m.ReviewedBy))
                throw new InvalidDataException("No reviewed input.");
            var reviewed = protection.Open<string>(m.Id, "approved", m.ApprovedInput);
            if (PrivacyPreview.ContainsObviousSensitiveData(reviewed)) throw new InvalidDataException("Review rejected.");
            // Persist reservation before the billable call. Multi-replica-safe, no retry after ambiguous call.
            int max = Math.Clamp(config.GetValue("EmailAgent:MaxDailyRequests", 10), 1, 100);
            var day = DateOnly.FromDateTime(Now);
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO emailagent."DailyQuota" ("Day", "Requests") VALUES ({day}, 1)
                ON CONFLICT ("Day") DO UPDATE SET "Requests" = emailagent."DailyQuota"."Requests" + 1
                WHERE emailagent."DailyQuota"."Requests" < {max}
                """, ct);
            if (changed != 1)
            {
                db.ChangeTracker.Clear();
                await FailAsync(m.Id, AgentStage.Analyzing, "DailyLimitReached", ct);
                return;
            }
            var result = await provider.AnalyzeAsync(reviewed, ct);
            var validation = AnalysisValidation.Validate(result, reviewed);
            var preview = protection.Open<PreparedMail>(m.Id, "preview", m.Preview);
            m.Result = protection.Seal(m.Id, "result", result);
            // Do not automatically restore bank details/passwords or other sensitive placeholders into drafts.
            // User can edit names and content before sending.
            var sender = m.Original is null ? null : protection.Open<OriginalMail>(m.Id, "original", m.Original);
            string RestoreSender(string value)
            {
                if (sender is null) return value;
                foreach (var (token, original) in preview.Replacements)
                    if (original == sender.SenderName || original == sender.SenderAddress)
                        value = value.Replace(token, original, StringComparison.Ordinal);
                return value;
            }
            m.Draft = protection.Seal(m.Id, "draft", new DraftMail(RestoreSender(result.DraftSubject), RestoreSender(result.DraftText)));
            m.Category = validation.Category; m.Priority = validation.Priority; m.ExplicitDueDate = validation.ExplicitDueDate;
            m.ReplyRequired = result.ReplyRequired; m.Stage = AgentStage.Analyzed;
            m.ErrorCode = preview.Incomplete ? "IncompleteDocumentReview" : null;
            m.UpdatedAtUtc = Now; m.Revision++;
            await db.SaveChangesAsync(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            db.ChangeTracker.Clear();
            await FailAsync(id.Value, AgentStage.Analyzing, "AnalysisFailed", ct);
        }
        finally { db.ChangeTracker.Clear(); }
    }

    private async Task<Guid?> ClaimAsync(AgentStage before, AgentStage after, CancellationToken ct)
    {
        var candidate = await db.AgentMessages.AsNoTracking().Where(x => x.Stage == before)
            .OrderBy(x => x.UpdatedAtUtc).ThenBy(x => x.Id).Select(x => new { x.Id, x.Revision }).FirstOrDefaultAsync(ct);
        if (candidate is null) return null;
        var now = Now;
        var count = await db.AgentMessages.Where(x => x.Id == candidate.Id && x.Stage == before && x.Revision == candidate.Revision)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Stage, after).SetProperty(x => x.Revision, x => x.Revision + 1)
                .SetProperty(x => x.UpdatedAtUtc, now), ct);
        return count == 1 ? candidate.Id : null;
    }

    private Task<int> FailAsync(Guid id, AgentStage from, string errorCode, CancellationToken ct) =>
        db.AgentMessages.Where(x => x.Id == id && x.Stage == from)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Stage, AgentStage.AnalysisFailed)
                .SetProperty(x => x.ErrorCode, errorCode).SetProperty(x => x.Revision, x => x.Revision + 1), ct);
}
