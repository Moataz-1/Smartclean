using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.infrastructure.Data.Config.CleanCheck
{
    public sealed class ContractLocationMonthConfiguration
        : IEntityTypeConfiguration<ContractLocationMonth>
    {
        public void Configure(
            EntityTypeBuilder<ContractLocationMonth> builder)
        {
            builder.ToTable(
                "ContractLocationMonths",
                "cleancheck",
                table =>
                {
                    table.HasCheckConstraint(
                        "CK_ContractLocationMonths_NonNegativeAmounts",
                        """
                        "RevenueNet" >= 0
                        AND "EmployeeCosts" >= 0
                        AND "EmployerCosts" >= 0
                        AND "MaterialCosts" >= 0
                        AND "TransportCosts" >= 0
                        AND "OtherAllocatedCosts" >= 0
                        """);
                });

            builder.HasKey(x => x.Id);

            builder.Property(x => x.RevenueNet)
                .HasPrecision(14, 2)
                .IsRequired();

            builder.Property(x => x.EmployeeCosts)
                .HasPrecision(14, 2)
                .IsRequired();

            builder.Property(x => x.EmployerCosts)
                .HasPrecision(14, 2)
                .IsRequired();

            builder.Property(x => x.MaterialCosts)
                .HasPrecision(14, 2)
                .IsRequired();

            builder.Property(x => x.TransportCosts)
                .HasPrecision(14, 2)
                .IsRequired();

            builder.Property(x => x.OtherAllocatedCosts)
                .HasPrecision(14, 2)
                .IsRequired();

            builder.HasOne(x => x.ContractMonth)
                .WithMany(x => x.LocationMonths)
                .HasForeignKey(x => new
                {
                    x.ContractId,
                    x.ContractMonthId
                })
                .HasPrincipalKey(x => new
                {
                    x.ContractId,
                    x.Id
                })
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.ContractLocation)
                .WithMany(x => x.MonthlyFinances)
                .HasForeignKey(x => new
                {
                    x.ContractId,
                    x.ContractLocationId
                })
                .HasPrincipalKey(x => new
                {
                    x.ContractId,
                    x.Id
                })
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasIndex(x => new
            {
                x.ContractMonthId,
                x.ContractLocationId
            })
                .IsUnique();
        }
    }
}