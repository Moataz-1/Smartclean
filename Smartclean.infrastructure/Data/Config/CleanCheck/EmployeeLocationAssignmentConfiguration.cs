using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.infrastructure.Data.Config.CleanCheck;

public sealed class EmployeeLocationAssignmentConfiguration
    : IEntityTypeConfiguration<EmployeeLocationAssignment>
{
    public void Configure(EntityTypeBuilder<EmployeeLocationAssignment> builder)
    {
        builder.ToTable("EmployeeLocationAssignments", "cleancheck", table =>
        {
            table.HasCheckConstraint("CK_EmployeeAssignments_Dates",
                "\"EndDate\" IS NULL OR \"EndDate\" >= \"StartDate\"");
            table.HasCheckConstraint("CK_EmployeeAssignments_Type",
                "\"AssignmentType\" IN (0, 1)");
        });
        builder.HasKey(x => x.Id);
        builder.HasOne(x => x.Location).WithMany()
            .HasForeignKey(x => new { x.CompanyId, x.LocationId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_EmployeeAssignments_Locations");
        builder.HasOne(x => x.EmployeeUser).WithMany()
            .HasForeignKey(x => x.EmployeeUserId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_EmployeeAssignments_Users");
        builder.HasIndex(x => new { x.CompanyId, x.LocationId, x.EmployeeUserId, x.StartDate })
            .IsUnique().HasDatabaseName("IX_EmployeeAssignments_Location_Employee_Start");
        builder.HasIndex(x => new { x.EmployeeUserId, x.StartDate, x.Id })
            .HasDatabaseName("IX_EmployeeAssignments_Employee_Start_Id");
        builder.HasIndex(x => new { x.CompanyId, x.LocationId, x.StartDate, x.Id })
            .HasDatabaseName("IX_EmployeeAssignments_Location_Start_Id");
    }
}
