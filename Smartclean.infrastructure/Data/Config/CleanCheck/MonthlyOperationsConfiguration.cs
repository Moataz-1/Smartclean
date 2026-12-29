using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.infrastructure.Data.Config.CleanCheck;

public sealed class SiteMonthlyReportConfiguration : IEntityTypeConfiguration<SiteMonthlyReport>
{
    public void Configure(EntityTypeBuilder<SiteMonthlyReport> b)
    {
        b.ToTable("SiteMonthlyReports", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_SiteMonthlyReports_Month", "EXTRACT(DAY FROM \"Month\") = 1");
            t.HasCheckConstraint("CK_SiteMonthlyReports_Size", "octet_length(\"Pdf\") BETWEEN 5 AND 5000000");
        });
        b.HasKey(x => x.Id);
        b.HasOne(x => x.Location).WithMany().HasForeignKey(x => new { x.CompanyId, x.LocationId }).HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_SiteMonthlyReports_Location");
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_SiteMonthlyReports_Creator");
        b.HasIndex(x => new { x.CompanyId, x.LocationId, x.Month }).HasDatabaseName("IX_SiteMonthlyReports_Site_Month").IsUnique();
        b.HasIndex(x => x.CreatedByUserId).HasDatabaseName("IX_SiteMonthlyReports_Creator");
    }
}

public sealed class ReportEmailPreferenceConfiguration : IEntityTypeConfiguration<ReportEmailPreference>
{
    public void Configure(EntityTypeBuilder<ReportEmailPreference> b)
    {
        b.ToTable("ReportEmailPreferences", "cleancheck", t =>
        {
        });
        b.HasKey(x => x.Id);
        b.HasOne(x => x.CompanyCustomer).WithMany().HasForeignKey(x => x.CompanyCustomerId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_ReportEmailPreferences_Customer");
        b.HasIndex(x => x.CompanyCustomerId).HasDatabaseName("IX_ReportEmailPreferences_Customer").IsUnique();
    }
}

public sealed class ReportEmailDeliveryConfiguration : IEntityTypeConfiguration<ReportEmailDelivery>
{
    public void Configure(EntityTypeBuilder<ReportEmailDelivery> b)
    {
        b.ToTable("ReportEmailDeliveries", "cleancheck", t =>
        {
        });
        b.HasKey(x => x.Id);
        b.HasOne(x => x.Report).WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_ReportEmailDeliveries_Report");
        b.HasOne(x => x.CompanyCustomer).WithMany().HasForeignKey(x => x.CompanyCustomerId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_ReportEmailDeliveries_Customer");
        b.HasIndex(x => new { x.ReportId, x.CompanyCustomerId }).HasDatabaseName("IX_ReportEmailDeliveries_Report_Customer").IsUnique();
        b.HasIndex(x => x.JobId).HasDatabaseName("IX_ReportEmailDeliveries_Job").IsUnique();
        b.HasIndex(x => x.CompanyCustomerId).HasDatabaseName("IX_ReportEmailDeliveries_Customer");
    }
}

public sealed class MonthlyBonusConfiguration : IEntityTypeConfiguration<MonthlyBonus>
{
    public void Configure(EntityTypeBuilder<MonthlyBonus> b)
    {
        b.ToTable("MonthlyBonuses", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_MonthlyBonuses_Range", "\"MaximumCents\" >= 0 AND \"AwardedCents\" BETWEEN 0 AND \"MaximumCents\" AND \"QualityBasisPoints\" BETWEEN 0 AND 10000 AND \"ScheduledDays\" > 0 AND \"CompletedDays\" BETWEEN 0 AND \"ScheduledDays\"");
        });
        b.HasKey(x => x.Id);
        b.HasOne(x => x.Finance).WithMany().HasForeignKey(x => x.FinanceId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_MonthlyBonuses_Finance");
        b.HasOne(x => x.Report).WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_MonthlyBonuses_Report");
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_MonthlyBonuses_Creator");
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ApprovedByUserId).OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_MonthlyBonuses_Approver");
        b.HasIndex(x => x.FinanceId).HasDatabaseName("IX_MonthlyBonuses_Finance").IsUnique();
        b.HasIndex(x => x.ReportId).HasDatabaseName("IX_MonthlyBonuses_Report");
        b.HasIndex(x => x.CreatedByUserId).HasDatabaseName("IX_MonthlyBonuses_Creator");
        b.HasIndex(x => x.ApprovedByUserId).HasDatabaseName("IX_MonthlyBonuses_Approver");
    }
}

public sealed class MonthlyBonusShareConfiguration : IEntityTypeConfiguration<MonthlyBonusShare>
{
    public void Configure(EntityTypeBuilder<MonthlyBonusShare> b)
    {
        b.ToTable("MonthlyBonusShares", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_MonthlyBonusShares_Amount", "\"AmountCents\" >= 0");
        });
        b.HasKey(x => x.Id);
        b.HasOne(x => x.Bonus).WithMany(x => x.Shares).HasForeignKey(x => x.BonusId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_MonthlyBonusShares_Bonus");
        b.HasOne(x => x.Participant).WithMany().HasForeignKey(x => x.ParticipantId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_MonthlyBonusShares_Participant");
        b.HasIndex(x => new { x.BonusId, x.ParticipantId }).HasDatabaseName("IX_MonthlyBonusShares_Bonus_Participant").IsUnique();
        b.HasIndex(x => x.ParticipantId).HasDatabaseName("IX_MonthlyBonusShares_Participant");
    }
}

public sealed class CleanCheckNotificationConfiguration : IEntityTypeConfiguration<CleanCheckNotification>
{
    public void Configure(EntityTypeBuilder<CleanCheckNotification> b)
    {
        b.ToTable("CleanCheckNotifications", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_CleanCheckNotifications_Time", "\"ReadAtUtc\" IS NULL OR \"ReadAtUtc\" >= \"CreatedAtUtc\"");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.RecipientRole).HasMaxLength(50).IsRequired();
        b.Property(x => x.EventKey).HasMaxLength(100).IsRequired();
        b.Property(x => x.Message).HasMaxLength(300).IsRequired();
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RecipientUserId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_CleanCheckNotifications_Recipient");
        b.HasOne(x => x.Location).WithMany().HasForeignKey(x => new { x.CompanyId, x.LocationId }).HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_CleanCheckNotifications_Location");
        b.HasIndex(x => new { x.RecipientUserId, x.EventKey }).HasDatabaseName("IX_CleanCheckNotifications_Recipient_Event").IsUnique();
        b.HasIndex(x => new { x.RecipientUserId, x.CreatedAtUtc, x.Id }).HasDatabaseName("IX_CleanCheckNotifications_Recipient_Date");
        b.HasIndex(x => new { x.CompanyId, x.LocationId }).HasDatabaseName("IX_CleanCheckNotifications_Location");
    }
}
