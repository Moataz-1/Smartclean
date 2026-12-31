using System.ComponentModel.DataAnnotations;
using Smartclean.Domain.Entities.EmailAgent;

namespace Smartclean.Contracts.DTO.EmailAgent;

public sealed record MailListItem(Guid Id, DateTime ReceivedAtUtc, AgentStage Stage, MailCategory Category,
    MailPriority Priority, DateOnly? ExplicitDueDate, bool? ReplyRequired, bool IsRead, int Revision, string? Subject = null, string? Sender = null);
public sealed record MailPage(int PageNumber, int PageSize, int TotalCount, IReadOnlyList<MailListItem> Data);
public sealed record AttachmentInfo(Guid Id, string Name, int Size, string Status);
public sealed record MailHeader(string Subject, string Sender);
public sealed record OriginalMail(string SenderName, string SenderAddress, string Subject, string Text, string? MessageId);
public sealed record DraftMail(string Subject, string Text);
public sealed record MailEvidence(string Value, string Evidence);
public sealed record MailDeadline(string Date, string Evidence, bool IsExplicit);
public sealed record MailAnalysis(string Summary, string Purpose, string Category, string Priority,
    bool ReplyRequired, MailEvidence[] Facts, MailDeadline[] Deadlines, string DraftSubject, string DraftText);
public sealed record MailDetail(MailListItem Item, OriginalMail? Original, AttachmentInfo[] Attachments,
    string? ReviewText, MailAnalysis? Analysis, DraftMail? Draft, string? ErrorCode,
    DateTime? SentAtUtc, string? ReviewedBy, string? SentBy);
public sealed record MailDashboard(int Unread, int AwaitingReview, int Pending, int Failed, int Overdue, int DueSoon);
public sealed record ApproveMailInput([property: Range(0, int.MaxValue)] int Revision,
    [property: Required, StringLength(24000, MinimumLength = 1)] string ReviewText,
    [property: Required] bool ConfirmExternalProcessing);
public sealed record ReviseDraftInput([property: Range(0, int.MaxValue)] int Revision,
    [property: Required, StringLength(250, MinimumLength = 1)] string Subject,
    [property: Required, StringLength(10000, MinimumLength = 1)] string Text);
public sealed record MailRevision([property: Range(0, int.MaxValue)] int Revision);
public sealed record SendMailInput([property: Range(0, int.MaxValue)] int Revision,
    [property: Required, StringLength(254)] string Recipient, bool ConfirmSend);
