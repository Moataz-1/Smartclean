using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.infrastructure.Data.Config.CleanCheck
{
    public sealed class ContractConfiguration
        : IEntityTypeConfiguration<Contract>
    {
        public void Configure(EntityTypeBuilder<Contract> builder)
        {
            builder.ToTable("Contracts", "cleancheck", table =>
            {
                table.HasCheckConstraint(
                    "CK_Contracts_DateRange",
                    "\"EndDate\" IS NULL OR \"EndDate\" >= \"StartDate\"");

                table.HasCheckConstraint(
                    "CK_Contracts_ActualEnd",
                    "\"ActualEndDate\" IS NULL OR (\"Status\" IN (2, 3) AND (\"EndDate\" IS NULL OR \"ActualEndDate\" <= \"EndDate\"))");

                table.HasCheckConstraint(
                    "CK_Contracts_Status",
                    "\"Status\" IN (0, 1, 2, 3)");
            });

            builder.HasKey(x => x.Id);

            builder.HasAlternateKey(x => new
            {
                x.CompanyId,
                x.Id
            });

            builder.Property(x => x.ContractNumber)
                .IsRequired()
                .HasMaxLength(50);

            builder.Property(x => x.Currency)
                .IsRequired()
                .HasMaxLength(3);

            builder.Property(x => x.StartDate)
                .IsRequired();

            builder.Property(x => x.Status)
                .IsRequired();

            builder.Property(x => x.CreatedAtUtc)
                .IsRequired();

            builder.HasOne(x => x.Company)
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasIndex(x => x.ContractNumber)
                .IsUnique();

            builder.HasIndex(x => new
            {
                x.CompanyId,
                x.Status,
                x.StartDate,
                x.Id
            });
        }
    }
}