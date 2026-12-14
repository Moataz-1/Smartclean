using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities;

namespace Smartclean.infrastructure.Data.Config
{
    public class EmailJobConfiguration
        : IEntityTypeConfiguration<EmailJob>
    {
        public void Configure(
            EntityTypeBuilder<EmailJob> builder)
        {
            builder.ToTable("EmailJobs");

            builder.HasKey(x => x.Id);

            builder.Property(x => x.RecipientEmail)
                .HasMaxLength(256);

            builder.Property(x => x.LastError)
                .HasMaxLength(250);

            builder.Property(x => x.Status)
                .IsRequired();

            builder.Property(x => x.Type)
                .IsRequired();

            builder.HasIndex(x => new
            {
                x.Status,
                x.NextAttemptAtUtc
            });

            builder.HasIndex(x => new
            {
                x.Status,
                x.LockedUntilUtc
            });

            builder.HasIndex(x => x.CreatedAtUtc);
        }
    }
}