using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.infrastructure.Data.Config.CleanCheck;

public sealed class CleaningPlanConfiguration : IEntityTypeConfiguration<CleaningPlan>
{
    public void Configure(EntityTypeBuilder<CleaningPlan> b)
    {
        b.ToTable("CleaningPlans", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_CleaningPlans_Workdays", "\"WorkdayMask\" BETWEEN 1 AND 127");
            t.HasCheckConstraint("CK_CleaningPlans_Approval", "(\"ApprovedAtUtc\" IS NULL AND \"EffectiveFrom\" IS NULL) OR (\"ApprovedAtUtc\" IS NOT NULL AND \"EffectiveFrom\" IS NOT NULL)");
            t.HasCheckConstraint("CK_CleaningPlans_Version", "\"Version\" > 0 AND \"Revision\" > 0");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.LocationId, x.Id });
        b.Property(x => x.CompanyId).HasColumnType("integer");
        b.Property(x => x.LocationId).HasColumnType("integer");
        b.Property(x => x.Version).HasColumnType("integer");
        b.Property(x => x.Revision).HasColumnType("integer").IsConcurrencyToken();
        b.Property(x => x.WorkdayMask).HasColumnType("integer");
        b.Property(x => x.Deadline).HasColumnType("time without time zone");
        b.Property(x => x.EffectiveFrom).HasColumnType("date");
        b.Property(x => x.CreatedAtUtc).HasColumnType("timestamp with time zone");
        b.Property(x => x.CreatedByUserId).HasColumnType("text");
        b.Property(x => x.ApprovedAtUtc).HasColumnType("timestamp with time zone");
        b.Property(x => x.ApprovedByUserId).HasColumnType("text");
        b.HasOne(x => x.Location).WithMany()
            .HasForeignKey(x => new { x.CompanyId, x.LocationId }).HasPrincipalKey(x => new { x.CompanyId, x.Id })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_CleaningPlans_Locations");
        b.HasOne<AppUser>().WithMany()
            .HasForeignKey(x => x.CreatedByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_CleaningPlans_Creator");
        b.HasOne<AppUser>().WithMany()
            .HasForeignKey(x => x.ApprovedByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_CleaningPlans_Approver");
        b.HasIndex(x => new { x.CompanyId, x.LocationId, x.Version }).HasDatabaseName("IX_CleaningPlans_Location_Version").IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.LocationId }).HasDatabaseName("IX_CleaningPlans_OneDraft").IsUnique().HasFilter("\"ApprovedAtUtc\" IS NULL");
        b.HasIndex(x => new { x.CompanyId, x.LocationId, x.EffectiveFrom }).HasDatabaseName("IX_CleaningPlans_Location_Effective").IsUnique().HasFilter("\"ApprovedAtUtc\" IS NOT NULL");
        b.HasIndex(x => x.CreatedByUserId).HasDatabaseName("IX_CleaningPlans_CreatedByUserId");
        b.HasIndex(x => x.ApprovedByUserId).HasDatabaseName("IX_CleaningPlans_ApprovedByUserId");
    }
}

public sealed class CleaningPlanItemConfiguration : IEntityTypeConfiguration<CleaningPlanItem>
{
    public void Configure(EntityTypeBuilder<CleaningPlanItem> b)
    {
        b.ToTable("CleaningPlanItems", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_CleaningPlanItems_Schedule", "(\"Frequency\" = 0 AND \"Day\" IS NULL) OR (\"Frequency\" = 1 AND \"Day\" IS NOT NULL AND \"Day\" BETWEEN 1 AND 7) OR (\"Frequency\" = 2 AND \"Day\" IS NOT NULL AND \"Day\" BETWEEN 1 AND 28)");
            t.HasCheckConstraint("CK_CleaningPlanItems_Position", "\"Position\" > 0");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.PlanId, x.Id });
        b.Property(x => x.PlanId).HasColumnType("integer");
        b.Property(x => x.Area).HasColumnType("character varying(100)").HasMaxLength(100).IsRequired();
        b.Property(x => x.Description).HasColumnType("character varying(300)").HasMaxLength(300).IsRequired();
        b.Property(x => x.Frequency).HasColumnType("integer");
        b.Property(x => x.Day).HasColumnType("integer");
        b.Property(x => x.Position).HasColumnType("integer");
        b.HasOne(x => x.Plan).WithMany(x => x.Items)
            .HasForeignKey(x => x.PlanId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_CleaningPlanItems_Plan");
        b.HasIndex(x => new { x.PlanId, x.Position }).HasDatabaseName("IX_CleaningPlanItems_Plan_Position").IsUnique();
    }
}

public sealed class CleaningExecutionConfiguration : IEntityTypeConfiguration<CleaningExecution>
{
    public void Configure(EntityTypeBuilder<CleaningExecution> b)
    {
        b.ToTable("CleaningExecutions", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_CleaningExecutions_Times", "(\"CompletedAtUtc\" IS NULL AND \"CompletedOnTime\" IS NULL) OR (\"CompletedAtUtc\" IS NOT NULL AND \"CompletedAtUtc\" >= \"StartedAtUtc\")");
            t.HasCheckConstraint("CK_CleaningExecutions_Revision", "\"Revision\" > 0");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.Id, x.PlanId });
        b.HasAlternateKey(x => new { x.CompanyId, x.LocationId, x.Id });
        b.Property(x => x.CompanyId).HasColumnType("integer");
        b.Property(x => x.LocationId).HasColumnType("integer");
        b.Property(x => x.PlanId).HasColumnType("integer");
        b.Property(x => x.WorkDate).HasColumnType("date");
        b.Property(x => x.StartedAtUtc).HasColumnType("timestamp with time zone");
        b.Property(x => x.CompletedAtUtc).HasColumnType("timestamp with time zone");
        b.Property(x => x.CompletedOnTime).HasColumnType("boolean");
        b.Property(x => x.Revision).HasColumnType("integer").IsConcurrencyToken();
        b.HasOne(x => x.Plan).WithMany()
            .HasForeignKey(x => new { x.CompanyId, x.LocationId, x.PlanId }).HasPrincipalKey(x => new { x.CompanyId, x.LocationId, x.Id })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_CleaningExecutions_Plan");
        b.HasIndex(x => new { x.CompanyId, x.LocationId, x.WorkDate }).HasDatabaseName("IX_CleaningExecutions_Location_Date").IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.LocationId, x.PlanId }).HasDatabaseName("IX_CleaningExecutions_Plan");
    }
}

public sealed class CleaningExecutionParticipantConfiguration : IEntityTypeConfiguration<CleaningExecutionParticipant>
{
    public void Configure(EntityTypeBuilder<CleaningExecutionParticipant> b)
    {
        b.ToTable("CleaningExecutionParticipants", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_CleaningParticipants_Excuse", "(\"ExcusedAtUtc\" IS NULL AND \"ExcuseReason\" IS NULL AND \"ExcusedByUserId\" IS NULL) OR (\"ExcusedAtUtc\" IS NOT NULL AND \"SignedAtUtc\" IS NULL AND \"ExcusedAtUtc\" >= \"JoinedAtUtc\" AND \"ExcuseReason\" IS NOT NULL)");
            t.HasCheckConstraint("CK_CleaningParticipants_Times", "\"SignedAtUtc\" IS NULL OR \"SignedAtUtc\" >= \"JoinedAtUtc\"");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.ExecutionId, x.Id });
        b.Property(x => x.ExecutionId).HasColumnType("integer");
        b.Property(x => x.EmployeeUserId).HasColumnType("text");
        b.Property(x => x.JoinedAtUtc).HasColumnType("timestamp with time zone");
        b.Property(x => x.SignedAtUtc).HasColumnType("timestamp with time zone");
        b.Property(x => x.ExcusedAtUtc).HasColumnType("timestamp with time zone");
        b.Property(x => x.ExcuseReason).HasMaxLength(500);
        b.HasOne<Smartclean.Domain.Entities.AppUser>().WithMany().HasForeignKey(x => x.ExcusedByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_CleaningParticipants_ExcusedBy");
        b.HasIndex(x => x.ExcusedByUserId).HasDatabaseName("IX_CleaningParticipants_ExcusedBy");

        b.HasOne(x => x.Execution).WithMany(x => x.Participants)
            .HasForeignKey(x => x.ExecutionId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_CleaningParticipants_Execution");
        b.HasOne(x => x.EmployeeUser).WithMany()
            .HasForeignKey(x => x.EmployeeUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_CleaningParticipants_Employee");
        b.HasIndex(x => new { x.ExecutionId, x.EmployeeUserId }).HasDatabaseName("IX_CleaningParticipants_Execution_Employee").IsUnique();
        b.HasIndex(x => x.EmployeeUserId).HasDatabaseName("IX_CleaningParticipants_Employee");
    }
}

public sealed class CleaningExecutionCheckConfiguration : IEntityTypeConfiguration<CleaningExecutionCheck>
{
    public void Configure(EntityTypeBuilder<CleaningExecutionCheck> b)
    {
        b.ToTable("CleaningExecutionChecks", "cleancheck", t =>
        {
            t.HasCheckConstraint("CK_CleaningChecks_Confirmation", "(\"CheckedByParticipantId\" IS NULL AND \"CheckedAtUtc\" IS NULL) OR (\"CheckedByParticipantId\" IS NOT NULL AND \"CheckedAtUtc\" IS NOT NULL)");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.ExecutionId).HasColumnType("integer");
        b.Property(x => x.PlanId).HasColumnType("integer");
        b.Property(x => x.PlanItemId).HasColumnType("integer");
        b.Property(x => x.CheckedByParticipantId).HasColumnType("integer");
        b.Property(x => x.CheckedAtUtc).HasColumnType("timestamp with time zone");
        b.HasOne(x => x.Execution).WithMany(x => x.Checks)
            .HasForeignKey(x => new { x.ExecutionId, x.PlanId }).HasPrincipalKey(x => new { x.Id, x.PlanId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_CleaningChecks_Execution");
        b.HasOne(x => x.PlanItem).WithMany()
            .HasForeignKey(x => new { x.PlanId, x.PlanItemId }).HasPrincipalKey(x => new { x.PlanId, x.Id })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_CleaningChecks_PlanItem");
        b.HasOne(x => x.CheckedByParticipant).WithMany()
            .HasForeignKey(x => new { x.ExecutionId, x.CheckedByParticipantId }).HasPrincipalKey(x => new { x.ExecutionId, x.Id })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_CleaningChecks_Participant");
        b.HasIndex(x => new { x.ExecutionId, x.PlanItemId }).HasDatabaseName("IX_CleaningChecks_Execution_Item").IsUnique();
        b.HasIndex(x => new { x.ExecutionId, x.PlanId }).HasDatabaseName("IX_CleaningChecks_Execution_Plan");
        b.HasIndex(x => new { x.PlanId, x.PlanItemId }).HasDatabaseName("IX_CleaningChecks_Plan_Item");
        b.HasIndex(x => new { x.ExecutionId, x.CheckedByParticipantId }).HasDatabaseName("IX_CleaningChecks_Participant");
    }
}
