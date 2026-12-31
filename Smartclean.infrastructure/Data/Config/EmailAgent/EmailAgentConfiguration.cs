using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities.EmailAgent;

namespace Smartclean.infrastructure.Data.Config.EmailAgent;

public sealed class MailboxCheckpointConfiguration : IEntityTypeConfiguration<MailboxCheckpoint>
{
    public void Configure(EntityTypeBuilder<MailboxCheckpoint> b)
    {
        b.ToTable("MailboxCheckpoints", "emailagent");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasMaxLength(64).ValueGeneratedNever();
    }
}

public sealed class AgentMessageConfiguration : IEntityTypeConfiguration<AgentMessage>
{
    public void Configure(EntityTypeBuilder<AgentMessage> b)
    {
        b.ToTable("Messages", "emailagent");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.MailboxId).HasMaxLength(64);
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.Property(x => x.ErrorCode).HasMaxLength(64);
        b.HasOne<MailboxCheckpoint>().WithMany().HasForeignKey(x => x.MailboxId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.MailboxId, x.UidValidity, x.Uid }).IsUnique();
        b.HasIndex(x => new { x.Stage, x.UpdatedAtUtc });
        b.HasIndex(x => new { x.ReceivedAtUtc, x.Id });
        b.HasIndex(x => new { x.Category, x.ReceivedAtUtc, x.Id });
        b.HasIndex(x => new { x.ExplicitDueDate, x.Id });
    }
}

public sealed class AgentAttachmentConfiguration : IEntityTypeConfiguration<AgentAttachment>
{
    public void Configure(EntityTypeBuilder<AgentAttachment> b)
    {
        b.ToTable("Attachments", "emailagent");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Status).HasMaxLength(32);
        b.HasOne(x => x.Message).WithMany(x => x.Attachments).HasForeignKey(x => x.MessageId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AgentDailyQuotaConfiguration : IEntityTypeConfiguration<AgentDailyQuota>
{
    public void Configure(EntityTypeBuilder<AgentDailyQuota> b)
    {
        b.ToTable("DailyQuota", "emailagent");
        b.HasKey(x => x.Day);
        b.Property(x => x.Day).ValueGeneratedNever();
    }
}
