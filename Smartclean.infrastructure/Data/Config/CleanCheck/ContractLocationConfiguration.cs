using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.infrastructure.Data.Config.CleanCheck
{
    public sealed class ContractLocationConfiguration
        : IEntityTypeConfiguration<ContractLocation>
    {
        public void Configure(
            EntityTypeBuilder<ContractLocation> builder)
        {
            builder.ToTable("ContractLocations", "cleancheck", table =>
            {
                table.HasCheckConstraint(
                    "CK_ContractLocations_Revenue",
                    "\"AgreedMonthlyRevenue\" >= 0");

                table.HasCheckConstraint(
                    "CK_ContractLocations_DateRange",
                    "\"EndDate\" IS NULL OR \"EndDate\" >= \"StartDate\"");
            });

            builder.HasKey(x => x.Id);

            builder.HasAlternateKey(x => new
            {
                x.ContractId,
                x.Id
            });

            builder.Property(x => x.AgreedMonthlyRevenue)
                .HasPrecision(14, 2)
                .IsRequired();

            builder.Property(x => x.StartDate)
                .IsRequired();

            builder.HasOne(x => x.Contract)
                .WithMany(x => x.ContractLocations)
                .HasForeignKey(x => new
                {
                    x.CompanyId,
                    x.ContractId
                })
                .HasPrincipalKey(x => new
                {
                    x.CompanyId,
                    x.Id
                })
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Location)
                .WithMany()
                .HasForeignKey(x => new
                {
                    x.CompanyId,
                    x.LocationId
                })
                .HasPrincipalKey(x => new
                {
                    x.CompanyId,
                    x.Id
                })
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasIndex(x => new
            {
                x.ContractId,
                x.LocationId
            })
                .IsUnique();

            builder.HasIndex(x => new
            {
                x.CompanyId,
                x.LocationId
            });
        }
    }
}