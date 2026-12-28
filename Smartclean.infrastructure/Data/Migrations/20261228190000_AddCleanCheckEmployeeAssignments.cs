using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations;

public partial class AddCleanCheckEmployeeAssignments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "EmployeeLocationAssignments",
            schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                CompanyId = table.Column<int>(type: "integer", nullable: false),
                LocationId = table.Column<int>(type: "integer", nullable: false),
                EmployeeUserId = table.Column<string>(type: "text", nullable: false),
                AssignmentType = table.Column<int>(type: "integer", nullable: false),
                StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EmployeeLocationAssignments", x => x.Id);
                table.CheckConstraint("CK_EmployeeAssignments_Dates", "\"EndDate\" IS NULL OR \"EndDate\" >= \"StartDate\"");
                table.CheckConstraint("CK_EmployeeAssignments_Type", "\"AssignmentType\" IN (0, 1)");
                table.ForeignKey("FK_EmployeeAssignments_Locations",
                    x => new { x.CompanyId, x.LocationId }, principalSchema: "cleancheck",
                    principalTable: "CleaningLocations", principalColumns: new[] { "CompanyId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_EmployeeAssignments_Users",
                    x => x.EmployeeUserId, principalTable: "AspNetUsers", principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_EmployeeAssignments_Employee_Start_Id",
            "EmployeeLocationAssignments", new[] { "EmployeeUserId", "StartDate", "Id" }, schema: "cleancheck");
        migrationBuilder.CreateIndex("IX_EmployeeAssignments_Location_Start_Id",
            "EmployeeLocationAssignments", new[] { "CompanyId", "LocationId", "StartDate", "Id" }, schema: "cleancheck");
        migrationBuilder.CreateIndex("IX_EmployeeAssignments_Location_Employee_Start",
            "EmployeeLocationAssignments", new[] { "CompanyId", "LocationId", "EmployeeUserId", "StartDate" },
            schema: "cleancheck", unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable("EmployeeLocationAssignments", "cleancheck");
}
