using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.infrastructure.Data.Config.CleanCheck
{
    public sealed class CleaningLocationConfiguration
        : IEntityTypeConfiguration<CleaningLocation>
    {
        public void Configure(
            EntityTypeBuilder<CleaningLocation> builder)
        {
            builder.ToTable(
                "CleaningLocations",
                "cleancheck",
                table => table.HasCheckConstraint(
                    "CK_CleaningLocations_AreaInSquareMeters_Positive",
                    "\"AreaInSquareMeters\" IS NULL OR \"AreaInSquareMeters\" > 0"));

            builder.HasKey(x => x.Id);
            builder.HasAlternateKey(x => new
            {
                x.CompanyId,
                x.Id
            });

            builder.Property(x => x.Name)
                .IsRequired()
                .HasMaxLength(200);

            builder.Property(x => x.Street)
                .IsRequired()
                .HasMaxLength(200);

            builder.Property(x => x.HouseNumber)
                .IsRequired()
                .HasMaxLength(20);

            builder.Property(x => x.ZipCode)
                .IsRequired()
                .HasMaxLength(10);

            builder.Property(x => x.City)
                .IsRequired()
                .HasMaxLength(100);

            builder.Property(x => x.AreaInSquareMeters)
                .HasPrecision(10, 2);

            builder.Property(x => x.IsActive)
                .IsRequired();

            builder.Property(x => x.CreatedAtUtc)
                .IsRequired();

            builder.HasOne(x => x.Company)
                .WithMany(x => x.Locations)
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasIndex(x => new
            {
                x.CompanyId,
                x.IsActive,
                x.Name,
                x.Id
            });

            builder.HasIndex(x => new
            {
                x.CompanyId,
                x.Name,
                x.Id
            });
        }
    }
}