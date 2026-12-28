using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations;

public partial class AddCleanCheckQualityManagement : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddUniqueConstraint(name: "AK_CleaningExecutions_CompanyId_LocationId_Id", schema: "cleancheck", table: "CleaningExecutions", columns: new[] { "CompanyId", "LocationId", "Id" });
        migrationBuilder.CreateTable(name: "CleaningComplaints", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                CompanyId = table.Column<int>(type: "integer", nullable: false),
                LocationId = table.Column<int>(type: "integer", nullable: false),
                ExecutionId = table.Column<int>(type: "integer", nullable: true),
                CustomerUserId = table.Column<string>(type: "text", nullable: true),
                AssignedEmployeeUserId = table.Column<string>(type: "text", nullable: true),
                Category = table.Column<int>(type: "integer", nullable: false),
                Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                IssueKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                ResponseDueAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                FirstResponseAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                ResolvedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                ClosedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                RequiresVisit = table.Column<bool>(type: "boolean", nullable: false),
                VisitCompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                Revision = table.Column<int>(type: "integer", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CleaningComplaints", x => x.Id);
                table.CheckConstraint("CK_CleaningComplaints_Range", "\"Category\" BETWEEN 0 AND 6 AND \"Status\" BETWEEN 0 AND 5 AND \"Revision\" > 0");
                table.CheckConstraint("CK_CleaningComplaints_Times", "\"ResponseDueAtUtc\" >= \"CreatedAtUtc\" AND (\"FirstResponseAtUtc\" IS NULL OR \"FirstResponseAtUtc\" >= \"CreatedAtUtc\") AND (\"ResolvedAtUtc\" IS NULL OR \"ResolvedAtUtc\" >= \"CreatedAtUtc\") AND (\"ClosedAtUtc\" IS NULL OR \"ClosedAtUtc\" >= \"ResolvedAtUtc\")");
                table.CheckConstraint("CK_CleaningComplaints_Visit", "\"VisitCompletedAtUtc\" IS NULL OR \"RequiresVisit\"");
                table.ForeignKey("FK_CleaningComplaints_Location", x => new { x.CompanyId, x.LocationId }, principalSchema: "cleancheck", principalTable: "CleaningLocations", principalColumns: new[] { "CompanyId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CleaningComplaints_Execution", x => new { x.CompanyId, x.LocationId, x.ExecutionId }, principalSchema: "cleancheck", principalTable: "CleaningExecutions", principalColumns: new[] { "CompanyId", "LocationId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CleaningComplaints_Customer", x => x.CustomerUserId, principalTable: "AspNetUsers", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
                table.ForeignKey("FK_CleaningComplaints_Employee", x => x.AssignedEmployeeUserId, principalTable: "AspNetUsers", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_CleaningComplaints_Site_Date", "CleaningComplaints", new[] { "CompanyId", "LocationId", "CreatedAtUtc", "Id" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_CleaningComplaints_Repeat", "CleaningComplaints", new[] { "CompanyId", "LocationId", "Category", "IssueKey", "CreatedAtUtc" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_CleaningComplaints_Assigned", "CleaningComplaints", new[] { "AssignedEmployeeUserId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_CleaningComplaints_Customer", "CleaningComplaints", new[] { "CustomerUserId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_CleaningComplaints_Execution", "CleaningComplaints", new[] { "CompanyId", "LocationId", "ExecutionId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_CleaningComplaints_Due", "CleaningComplaints", new[] { "ResponseDueAtUtc" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateTable(name: "ComplaintEvents", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ComplaintId = table.Column<int>(type: "integer", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                ActorUserId = table.Column<string>(type: "text", nullable: true),
                Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Revision = table.Column<int>(type: "integer", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ComplaintEvents", x => x.Id);
                table.CheckConstraint("CK_ComplaintEvents_Range", "\"Status\" BETWEEN 0 AND 5 AND \"Revision\" > 0");
                table.ForeignKey("FK_ComplaintEvents_Complaint", x => x.ComplaintId, principalSchema: "cleancheck", principalTable: "CleaningComplaints", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_ComplaintEvents_Actor", x => x.ActorUserId, principalTable: "AspNetUsers", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_ComplaintEvents_Revision", "ComplaintEvents", new[] { "ComplaintId", "Revision" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_ComplaintEvents_Actor", "ComplaintEvents", new[] { "ActorUserId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateTable(name: "OfficeInspections", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                CompanyId = table.Column<int>(type: "integer", nullable: false),
                LocationId = table.Column<int>(type: "integer", nullable: false),
                Month = table.Column<DateOnly>(type: "date", nullable: false),
                InspectedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                InspectorUserId = table.Column<string>(type: "text", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OfficeInspections", x => x.Id);
                table.CheckConstraint("CK_OfficeInspections_Month", "EXTRACT(DAY FROM \"Month\") = 1");
                table.ForeignKey("FK_OfficeInspections_Location", x => new { x.CompanyId, x.LocationId }, principalSchema: "cleancheck", principalTable: "CleaningLocations", principalColumns: new[] { "CompanyId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_OfficeInspections_Inspector", x => x.InspectorUserId, principalTable: "AspNetUsers", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_OfficeInspections_Site_Month", "OfficeInspections", new[] { "CompanyId", "LocationId", "Month" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_OfficeInspections_Inspector", "OfficeInspections", new[] { "InspectorUserId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateTable(name: "OfficeInspectionItems", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                InspectionId = table.Column<int>(type: "integer", nullable: false),
                Area = table.Column<int>(type: "integer", nullable: false),
                Condition = table.Column<int>(type: "integer", nullable: false),
                Observation = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                Recommendation = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OfficeInspectionItems", x => x.Id);
                table.CheckConstraint("CK_OfficeInspectionItems_Range", "\"Area\" BETWEEN 0 AND 5 AND \"Condition\" BETWEEN 0 AND 2");
                table.ForeignKey("FK_OfficeInspectionItems_Inspection", x => x.InspectionId, principalSchema: "cleancheck", principalTable: "OfficeInspections", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_OfficeInspectionItems_Inspection_Area", "OfficeInspectionItems", new[] { "InspectionId", "Area" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateTable(name: "OfficeInspectionPhotos", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ItemId = table.Column<int>(type: "integer", nullable: false),
                Jpeg = table.Column<byte[]>(type: "bytea", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OfficeInspectionPhotos", x => x.Id);
                table.CheckConstraint("CK_OfficeInspectionPhotos_Size", "octet_length(\"Jpeg\") BETWEEN 4 AND 1000000");
                table.ForeignKey("FK_OfficeInspectionPhotos_Item", x => x.ItemId, principalSchema: "cleancheck", principalTable: "OfficeInspectionItems", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_OfficeInspectionPhotos_Item", "OfficeInspectionPhotos", new[] { "ItemId" }, schema: "cleancheck", unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "OfficeInspectionPhotos", schema: "cleancheck");
        migrationBuilder.DropTable(name: "OfficeInspectionItems", schema: "cleancheck");
        migrationBuilder.DropTable(name: "OfficeInspections", schema: "cleancheck");
        migrationBuilder.DropTable(name: "ComplaintEvents", schema: "cleancheck");
        migrationBuilder.DropTable(name: "CleaningComplaints", schema: "cleancheck");
        migrationBuilder.DropUniqueConstraint(name: "AK_CleaningExecutions_CompanyId_LocationId_Id", schema: "cleancheck", table: "CleaningExecutions");
    }
}
