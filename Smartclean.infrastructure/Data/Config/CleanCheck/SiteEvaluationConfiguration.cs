using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.infrastructure.Data.Config.CleanCheck;

public sealed class SiteEvaluationConfiguration : IEntityTypeConfiguration<SiteEvaluation>
{
    public const string Stars = "\"Stars\" BETWEEN 1 AND 5 AND ((\"Kind\" = 0 AND \"CleanlinessStars\" IS NULL AND \"ThoroughnessStars\" IS NULL AND \"ChecklistStars\" IS NULL) OR (\"Kind\" = 1 AND \"CleanlinessStars\" IS NOT NULL AND \"CleanlinessStars\" BETWEEN 1 AND 5 AND \"ThoroughnessStars\" IS NOT NULL AND \"ThoroughnessStars\" BETWEEN 1 AND 5 AND \"ChecklistStars\" IS NOT NULL AND \"ChecklistStars\" BETWEEN 1 AND 5))";
    public const string Period = "(\"Kind\" = 0 AND EXTRACT(ISODOW FROM \"PeriodStart\") = 1 AND \"PeriodEnd\" = \"PeriodStart\" + 6) OR (\"Kind\" = 1 AND EXTRACT(DAY FROM \"PeriodStart\") = 1 AND \"PeriodEnd\" = (\"PeriodStart\" + INTERVAL '1 month' - INTERVAL '1 day')::date)";
    public const string Publication = "\"Publication\" BETWEEN 0 AND 3 AND ((\"Kind\" = 0 AND \"Publication\" = 0) OR \"Kind\" = 1) AND ((\"Publication\" = 2 AND \"PublishedAtUtc\" IS NOT NULL) OR (\"Publication\" <> 2 AND \"PublishedAtUtc\" IS NULL)) AND (\"Publication\" IN (1,2) OR \"PublicComment\" IS NULL)";
    public void Configure(EntityTypeBuilder<SiteEvaluation> b)
    {
        b.ToTable("SiteEvaluations", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_SiteEvaluations_Stars", Stars);
            t.HasCheckConstraint("CK_SiteEvaluations_Period", Period);
            t.HasCheckConstraint("CK_SiteEvaluations_Publication", Publication);
            t.HasCheckConstraint("CK_SiteEvaluations_Revision", "\"Revision\" > 0");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.Property(x => x.Comment).HasMaxLength(2000);
        b.Property(x => x.PublicComment).HasMaxLength(1000);
        b.HasOne(x => x.Location).WithMany().HasForeignKey(x => new { x.CompanyId, x.LocationId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_SiteEvaluations_Location");
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CustomerUserId).OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("FK_SiteEvaluations_Customer");
        b.HasIndex(x => new { x.CompanyId, x.LocationId, x.Kind, x.PeriodStart }).IsUnique()
            .HasDatabaseName("IX_SiteEvaluations_Site_Period");
        b.HasIndex(x => new { x.CompanyId, x.LocationId, x.PeriodStart, x.Id })
            .HasDatabaseName("IX_SiteEvaluations_Site_History");
        b.HasIndex(x => new { x.PublishedAtUtc, x.Id }).HasFilter("\"Publication\" = 2 AND \"CustomerUserId\" IS NOT NULL")
            .HasDatabaseName("IX_SiteEvaluations_Public");
    }
}
