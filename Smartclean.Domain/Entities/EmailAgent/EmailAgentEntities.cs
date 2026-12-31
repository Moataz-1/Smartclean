namespace Smartclean.Domain.Entities.EmailAgent;

public enum AgentStage
{
    Received, Preparing, ReviewRequired, Queued, Analyzing, Analyzed, AnalysisFailed,
    Blocked, Sending, Sent, DeliveryUnknown
}

public enum MailCategory
{
    Unknown, QuoteRequest, CustomerRequest, Complaint, Contract, Invoice, Reminder,
    Cancellation, Appointment, Application, Authority, Supplier, SuspectedSpam, Other
}

public enum MailPriority { Unknown, Low, Normal, High }

public sealed class MailboxCheckpoint
{
    public required string Id { get; set; }
    public long UidValidity { get; set; }
    public long LastUid { get; set; }
    public DateTime InitializedAtUtc { get; set; }
}

public sealed class AgentMessage
{
    public Guid Id { get; set; }
    public required string MailboxId { get; set; }
    public long UidValidity { get; set; }
    public long Uid { get; set; }
    public DateTime ReceivedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public AgentStage Stage { get; set; }
    public int Revision { get; set; }
    public byte[]? Header { get; set; }
    public byte[]? Original { get; set; }
    public byte[]? Preview { get; set; }
    public byte[]? ApprovedInput { get; set; }
    public byte[]? Result { get; set; }
    public byte[]? Draft { get; set; }
    public MailCategory Category { get; set; }
    public MailPriority Priority { get; set; }
    public DateOnly? ExplicitDueDate { get; set; }
    public bool? ReplyRequired { get; set; }
    public bool IsRead { get; set; }
    public string? ErrorCode { get; set; }
    public string? ReviewedBy { get; set; }
    public string? SentBy { get; set; }
    public DateTime? SentAtUtc { get; set; }
    public ICollection<AgentAttachment> Attachments { get; set; } = [];
}

public sealed class AgentAttachment
{
    public Guid Id { get; set; }
    public Guid MessageId { get; set; }
    public AgentMessage Message { get; set; } = null!;
    public byte[]? Content { get; set; }
    public byte[] Metadata { get; set; } = [];
    public int Size { get; set; }
    public string Status { get; set; } = "Pending";
}

public sealed class AgentDailyQuota
{
    public DateOnly Day { get; set; }
    public int Requests { get; set; }
}
