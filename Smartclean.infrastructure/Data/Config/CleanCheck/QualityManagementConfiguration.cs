using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.infrastructure.Data.Config.CleanCheck;

public sealed class CleaningComplaintConfiguration : IEntityTypeConfiguration<CleaningComplaint>
{
    public void Configure(EntityTypeBuilder<CleaningComplaint> b)
    {
        b.ToTable("CleaningComplaints", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_CleaningComplaints_Range", "\"Category\" BETWEEN 0 AND 6 AND \"Status\" BETWEEN 0 AND 5 AND \"Revision\" > 0");
            t.HasCheckConstraint("CK_CleaningComplaints_Times", "\"ResponseDueAtUtc\" >= \"CreatedAtUtc\" AND (\"FirstResponseAtUtc\" IS NULL OR \"FirstResponseAtUtc\" >= \"CreatedAtUtc\") AND (\"ResolvedAtUtc\" IS NULL OR \"ResolvedAtUtc\" >= \"CreatedAtUtc\") AND (\"ClosedAtUtc\" IS NULL OR \"ClosedAtUtc\" >= \"ResolvedAtUtc\")");
            t.HasCheckConstraint("CK_CleaningComplaints_Visit", "\"VisitCompletedAtUtc\" IS NULL OR \"RequiresVisit\"");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.IssueKey).HasMaxLength(200).IsRequired();
        b.Property(x => x.Description).HasMaxLength(2000).IsRequired();
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.HasOne(x => x.Location).WithMany().HasForeignKey(x => new { x.CompanyId, x.LocationId }).HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_CleaningComplaints_Location");
        b.HasOne(x => x.Execution).WithMany().HasForeignKey(x => new { x.CompanyId, x.LocationId, x.ExecutionId }).HasPrincipalKey(x => new { x.CompanyId, x.LocationId, x.Id }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_CleaningComplaints_Execution");
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CustomerUserId).OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_CleaningComplaints_Customer");
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AssignedEmployeeUserId).OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_CleaningComplaints_Employee");
        b.HasIndex(x => new { x.CompanyId, x.LocationId, x.CreatedAtUtc, x.Id }).HasDatabaseName("IX_CleaningComplaints_Site_Date");
        b.HasIndex(x => new { x.CompanyId, x.LocationId, x.Category, x.IssueKey, x.CreatedAtUtc }).HasDatabaseName("IX_CleaningComplaints_Repeat");
        b.HasIndex(x => x.AssignedEmployeeUserId).HasDatabaseName("IX_CleaningComplaints_Assigned");
        b.HasIndex(x => x.CustomerUserId).HasDatabaseName("IX_CleaningComplaints_Customer");
        b.HasIndex(x => new { x.CompanyId, x.LocationId, x.ExecutionId }).HasDatabaseName("IX_CleaningComplaints_Execution");
        b.HasIndex(x => x.ResponseDueAtUtc).HasDatabaseName("IX_CleaningComplaints_Due");
    }
}

public sealed class ComplaintEventConfiguration : IEntityTypeConfiguration<ComplaintEvent>
{
    public void Configure(EntityTypeBuilder<ComplaintEvent> b)
    {
        b.ToTable("ComplaintEvents", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_ComplaintEvents_Range", "\"Status\" BETWEEN 0 AND 5 AND \"Revision\" > 0");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.HasOne(x => x.Complaint).WithMany(x => x.Events).HasForeignKey(x => x.ComplaintId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_ComplaintEvents_Complaint");
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_ComplaintEvents_Actor");
        b.HasIndex(x => new { x.ComplaintId, x.Revision }).HasDatabaseName("IX_ComplaintEvents_Revision").IsUnique();
        b.HasIndex(x => x.ActorUserId).HasDatabaseName("IX_ComplaintEvents_Actor");
    }
}

public sealed class OfficeInspectionConfiguration : IEntityTypeConfiguration<OfficeInspection>
{
    public void Configure(EntityTypeBuilder<OfficeInspection> b)
    {
        b.ToTable("OfficeInspections", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_OfficeInspections_Month", "EXTRACT(DAY FROM \"Month\") = 1");
        });
        b.HasKey(x => x.Id);
        b.HasOne(x => x.Location).WithMany().HasForeignKey(x => new { x.CompanyId, x.LocationId }).HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_OfficeInspections_Location");
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.InspectorUserId).OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_OfficeInspections_Inspector");
        b.HasIndex(x => new { x.CompanyId, x.LocationId, x.Month }).HasDatabaseName("IX_OfficeInspections_Site_Month").IsUnique();
        b.HasIndex(x => x.InspectorUserId).HasDatabaseName("IX_OfficeInspections_Inspector");
    }
}

public sealed class OfficeInspectionItemConfiguration : IEntityTypeConfiguration<OfficeInspectionItem>
{
    public void Configure(EntityTypeBuilder<OfficeInspectionItem> b)
    {
        b.ToTable("OfficeInspectionItems", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_OfficeInspectionItems_Range", "\"Area\" BETWEEN 0 AND 5 AND \"Condition\" BETWEEN 0 AND 2");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Observation).HasMaxLength(1000);
        b.Property(x => x.Recommendation).HasMaxLength(1000);
        b.HasOne(x => x.Inspection).WithMany(x => x.Items).HasForeignKey(x => x.InspectionId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_OfficeInspectionItems_Inspection");
        b.HasIndex(x => new { x.InspectionId, x.Area }).HasDatabaseName("IX_OfficeInspectionItems_Inspection_Area").IsUnique();
    }
}

public sealed class OfficeInspectionPhotoConfiguration : IEntityTypeConfiguration<OfficeInspectionPhoto>
{
    public void Configure(EntityTypeBuilder<OfficeInspectionPhoto> b)
    {
        b.ToTable("OfficeInspectionPhotos", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_OfficeInspectionPhotos_Size", "octet_length(\"Jpeg\") BETWEEN 4 AND 1000000");
        });
        b.HasKey(x => x.Id);
        b.HasOne(x => x.Item).WithOne(x => x.Photo).HasForeignKey<OfficeInspectionPhoto>(x => x.ItemId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_OfficeInspectionPhotos_Item");
        b.HasIndex(x => x.ItemId).HasDatabaseName("IX_OfficeInspectionPhotos_Item").IsUnique();
    }
}
