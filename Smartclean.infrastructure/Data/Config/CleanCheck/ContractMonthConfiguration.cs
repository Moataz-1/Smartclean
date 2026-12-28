using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.infrastructure.Data.Config.CleanCheck
{
    public sealed class ContractMonthConfiguration
        : IEntityTypeConfiguration<ContractMonth>
    {
        public void Configure(
            EntityTypeBuilder<ContractMonth> builder)
        {
            builder.ToTable("ContractMonths", "cleancheck", table =>
            {
                table.HasCheckConstraint(
                    "CK_ContractMonths_FirstDayOfMonth",
                    "EXTRACT(DAY FROM \"Month\") = 1");

                table.HasCheckConstraint(
                    "CK_ContractMonths_Status",
                    "\"Status\" IN (0, 1)");

                table.HasCheckConstraint(
                    "CK_ContractMonths_ClosingState",
                    """
                    (
                        "Status" = 0
                        AND "ClosedAtUtc" IS NULL
                        AND "ClosedByUserId" IS NULL
                    )
                    OR
                    (
                        "Status" = 1
                        AND "ClosedAtUtc" IS NOT NULL
                    )
                    """);
            });

            builder.HasKey(x => x.Id);

            builder.HasAlternateKey(x => new
            {
                x.ContractId,
                x.Id
            });

            builder.Property(x => x.Month)
                .IsRequired();

            builder.Property(x => x.Status)
                .IsRequired();

            builder.HasOne(x => x.Contract)
                .WithMany(x => x.Months)
                .HasForeignKey(x => x.ContractId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.ClosedByUser)
                .WithMany()
                .HasForeignKey(x => x.ClosedByUserId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.HasIndex(x => new
            {
                x.ContractId,
                x.Month
            })
                .IsUnique();
        }
    }
}