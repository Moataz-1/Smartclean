using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.infrastructure.Data.Config.CleanCheck
{
    public class CompanyCustomerConfiguration
        : IEntityTypeConfiguration<CompanyCustomer>
    {
        public void Configure(
            EntityTypeBuilder<CompanyCustomer> builder)
        {
            builder.ToTable("CompanyCustomers", "cleancheck");

            builder.HasKey(x => x.Id);
            builder.HasAlternateKey(x => new
            {
                x.CompanyId,
                x.Id
            });

            builder.Property(x => x.CustomerUserId)
                .IsRequired();

            builder.Property(x => x.CreatedAtUtc)
                .IsRequired();

            builder.HasOne(x => x.Company)
                .WithMany(x => x.Customers)
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.CustomerUser)
                .WithMany()
                .HasForeignKey(x => x.CustomerUserId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasIndex(x => new
            {
                x.CompanyId,
                x.CustomerUserId
            })
            .IsUnique();

            builder.HasIndex(x => x.CustomerUserId);
        }
    }
}