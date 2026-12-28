using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations;

public partial class AddCleanCheckCleaningWorkflow : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(name: "CleaningPlans", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                CompanyId = table.Column<int>(type: "integer", nullable: false),
                LocationId = table.Column<int>(type: "integer", nullable: false),
                Version = table.Column<int>(type: "integer", nullable: false),
                Revision = table.Column<int>(type: "integer", nullable: false),
                WorkdayMask = table.Column<int>(type: "integer", nullable: false),
                Deadline = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedByUserId = table.Column<string>(type: "text", nullable: true),
                ApprovedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                ApprovedByUserId = table.Column<string>(type: "text", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CleaningPlans", x => x.Id);
                table.UniqueConstraint("AK_CleaningPlans_CompanyId_LocationId_Id", x => new { x.CompanyId, x.LocationId, x.Id });
                table.CheckConstraint("CK_CleaningPlans_Workdays", "\"WorkdayMask\" BETWEEN 1 AND 127");
                table.CheckConstraint("CK_CleaningPlans_Approval", "(\"ApprovedAtUtc\" IS NULL AND \"EffectiveFrom\" IS NULL) OR (\"ApprovedAtUtc\" IS NOT NULL AND \"EffectiveFrom\" IS NOT NULL)");
                table.CheckConstraint("CK_CleaningPlans_Version", "\"Version\" > 0 AND \"Revision\" > 0");
                table.ForeignKey("FK_CleaningPlans_Locations", x => new { x.CompanyId, x.LocationId }, principalSchema: "cleancheck", principalTable: "CleaningLocations", principalColumns: new[] { "CompanyId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CleaningPlans_Creator", x => x.CreatedByUserId, principalTable: "AspNetUsers", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
                table.ForeignKey("FK_CleaningPlans_Approver", x => x.ApprovedByUserId, principalTable: "AspNetUsers", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_CleaningPlans_Location_Version", "CleaningPlans", new[] { "CompanyId", "LocationId", "Version" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_CleaningPlans_OneDraft", "CleaningPlans", new[] { "CompanyId", "LocationId" }, schema: "cleancheck", unique: true, filter: "\"ApprovedAtUtc\" IS NULL");
        migrationBuilder.CreateIndex("IX_CleaningPlans_Location_Effective", "CleaningPlans", new[] { "CompanyId", "LocationId", "EffectiveFrom" }, schema: "cleancheck", unique: true, filter: "\"ApprovedAtUtc\" IS NOT NULL");
        migrationBuilder.CreateIndex("IX_CleaningPlans_CreatedByUserId", "CleaningPlans", new[] { "CreatedByUserId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_CleaningPlans_ApprovedByUserId", "CleaningPlans", new[] { "ApprovedByUserId" }, schema: "cleancheck", unique: false);

        migrationBuilder.CreateTable(name: "CleaningPlanItems", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PlanId = table.Column<int>(type: "integer", nullable: false),
                Area = table.Column<string>(type: "character varying(100)", nullable: false, maxLength: 100),
                Description = table.Column<string>(type: "character varying(300)", nullable: false, maxLength: 300),
                Frequency = table.Column<int>(type: "integer", nullable: false),
                Day = table.Column<int>(type: "integer", nullable: true),
                Position = table.Column<int>(type: "integer", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CleaningPlanItems", x => x.Id);
                table.UniqueConstraint("AK_CleaningPlanItems_PlanId_Id", x => new { x.PlanId, x.Id });
                table.CheckConstraint("CK_CleaningPlanItems_Schedule", "(\"Frequency\" = 0 AND \"Day\" IS NULL) OR (\"Frequency\" = 1 AND \"Day\" IS NOT NULL AND \"Day\" BETWEEN 1 AND 7) OR (\"Frequency\" = 2 AND \"Day\" IS NOT NULL AND \"Day\" BETWEEN 1 AND 28)");
                table.CheckConstraint("CK_CleaningPlanItems_Position", "\"Position\" > 0");
                table.ForeignKey("FK_CleaningPlanItems_Plan", x => x.PlanId, principalSchema: "cleancheck", principalTable: "CleaningPlans", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_CleaningPlanItems_Plan_Position", "CleaningPlanItems", new[] { "PlanId", "Position" }, schema: "cleancheck", unique: true);

        migrationBuilder.CreateTable(name: "CleaningExecutions", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                CompanyId = table.Column<int>(type: "integer", nullable: false),
                LocationId = table.Column<int>(type: "integer", nullable: false),
                PlanId = table.Column<int>(type: "integer", nullable: false),
                WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                CompletedOnTime = table.Column<bool>(type: "boolean", nullable: true),
                Revision = table.Column<int>(type: "integer", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CleaningExecutions", x => x.Id);
                table.UniqueConstraint("AK_CleaningExecutions_Id_PlanId", x => new { x.Id, x.PlanId });
                table.CheckConstraint("CK_CleaningExecutions_Times", "(\"CompletedAtUtc\" IS NULL AND \"CompletedOnTime\" IS NULL) OR (\"CompletedAtUtc\" IS NOT NULL AND \"CompletedAtUtc\" >= \"StartedAtUtc\")");
                table.CheckConstraint("CK_CleaningExecutions_Revision", "\"Revision\" > 0");
                table.ForeignKey("FK_CleaningExecutions_Plan", x => new { x.CompanyId, x.LocationId, x.PlanId }, principalSchema: "cleancheck", principalTable: "CleaningPlans", principalColumns: new[] { "CompanyId", "LocationId", "Id" }, onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("IX_CleaningExecutions_Location_Date", "CleaningExecutions", new[] { "CompanyId", "LocationId", "WorkDate" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_CleaningExecutions_Plan", "CleaningExecutions", new[] { "CompanyId", "LocationId", "PlanId" }, schema: "cleancheck", unique: false);

        migrationBuilder.CreateTable(name: "CleaningExecutionParticipants", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ExecutionId = table.Column<int>(type: "integer", nullable: false),
                EmployeeUserId = table.Column<string>(type: "text", nullable: true),
                JoinedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                SignedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CleaningExecutionParticipants", x => x.Id);
                table.UniqueConstraint("AK_CleaningExecutionParticipants_ExecutionId_Id", x => new { x.ExecutionId, x.Id });
                table.CheckConstraint("CK_CleaningParticipants_Times", "\"SignedAtUtc\" IS NULL OR \"SignedAtUtc\" >= \"JoinedAtUtc\"");
                table.ForeignKey("FK_CleaningParticipants_Execution", x => x.ExecutionId, principalSchema: "cleancheck", principalTable: "CleaningExecutions", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CleaningParticipants_Employee", x => x.EmployeeUserId, principalTable: "AspNetUsers", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_CleaningParticipants_Execution_Employee", "CleaningExecutionParticipants", new[] { "ExecutionId", "EmployeeUserId" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_CleaningParticipants_Employee", "CleaningExecutionParticipants", new[] { "EmployeeUserId" }, schema: "cleancheck", unique: false);

        migrationBuilder.CreateTable(name: "CleaningExecutionChecks", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ExecutionId = table.Column<int>(type: "integer", nullable: false),
                PlanId = table.Column<int>(type: "integer", nullable: false),
                PlanItemId = table.Column<int>(type: "integer", nullable: false),
                CheckedByParticipantId = table.Column<int>(type: "integer", nullable: true),
                CheckedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CleaningExecutionChecks", x => x.Id);
                table.CheckConstraint("CK_CleaningChecks_Confirmation", "(\"CheckedByParticipantId\" IS NULL AND \"CheckedAtUtc\" IS NULL) OR (\"CheckedByParticipantId\" IS NOT NULL AND \"CheckedAtUtc\" IS NOT NULL)");
                table.ForeignKey("FK_CleaningChecks_Execution", x => new { x.ExecutionId, x.PlanId }, principalSchema: "cleancheck", principalTable: "CleaningExecutions", principalColumns: new[] { "Id", "PlanId" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CleaningChecks_PlanItem", x => new { x.PlanId, x.PlanItemId }, principalSchema: "cleancheck", principalTable: "CleaningPlanItems", principalColumns: new[] { "PlanId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CleaningChecks_Participant", x => new { x.ExecutionId, x.CheckedByParticipantId }, principalSchema: "cleancheck", principalTable: "CleaningExecutionParticipants", principalColumns: new[] { "ExecutionId", "Id" }, onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("IX_CleaningChecks_Execution_Item", "CleaningExecutionChecks", new[] { "ExecutionId", "PlanItemId" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_CleaningChecks_Execution_Plan", "CleaningExecutionChecks", new[] { "ExecutionId", "PlanId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_CleaningChecks_Plan_Item", "CleaningExecutionChecks", new[] { "PlanId", "PlanItemId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_CleaningChecks_Participant", "CleaningExecutionChecks", new[] { "ExecutionId", "CheckedByParticipantId" }, schema: "cleancheck", unique: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("CleaningExecutionChecks", "cleancheck");
        migrationBuilder.DropTable("CleaningExecutionParticipants", "cleancheck");
        migrationBuilder.DropTable("CleaningExecutions", "cleancheck");
        migrationBuilder.DropTable("CleaningPlanItems", "cleancheck");
        migrationBuilder.DropTable("CleaningPlans", "cleancheck");
    }
}
