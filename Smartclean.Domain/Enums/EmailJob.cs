using Smartclean.Domain.Enums;

namespace Smartclean.Domain.Entities
{
    public class EmailJob
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public EmailJobType Type { get; set; }

        public EmailJobStatus Status { get; set; }
            = EmailJobStatus.Pending;

        public string? RecipientEmail { get; set; }

        public string? UserId { get; set; }

        public int Attempts { get; set; }

        public DateTime CreatedAtUtc { get; set; }
            = DateTime.UtcNow;

        public DateTime NextAttemptAtUtc { get; set; }
            = DateTime.UtcNow;

        public DateTime? ProcessedAtUtc { get; set; }

        public DateTime? LockedUntilUtc { get; set; }

        public Guid? LockId { get; set; }

        public string? LastError { get; set; }
    }
}