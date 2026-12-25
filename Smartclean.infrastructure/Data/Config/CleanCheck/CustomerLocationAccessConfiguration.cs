using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.infrastructure.Data.Config.CleanCheck
{
    public sealed class CustomerLocationAccessConfiguration
        : IEntityTypeConfiguration<CustomerLocationAccess>
    {
        public void Configure(
            EntityTypeBuilder<CustomerLocationAccess> builder)
        {
            builder.ToTable(
                "CustomerLocationAccess",
                "cleancheck");

            builder.HasKey(x => x.Id);

            builder.Property(x => x.GrantedAtUtc)
                .IsRequired();

            builder.HasOne(x => x.CompanyCustomer)
                .WithMany(x => x.LocationAccesses)
                .HasForeignKey(x => new
                {
                    x.CompanyId,
                    x.CompanyCustomerId
                })
                .HasPrincipalKey(x => new
                {
                    x.CompanyId,
                    x.Id
                })
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasOne(x => x.Location)
                .WithMany(x => x.CustomerAccesses)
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
                x.CompanyCustomerId,
                x.LocationId
            })
            .IsUnique();

            builder.HasIndex(x => new
            {
                x.CompanyId,
                x.LocationId
            });

            builder.HasIndex(x => new
            {
                x.CompanyId,
                x.CompanyCustomerId
            });
        }
    }
}