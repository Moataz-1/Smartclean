using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations;

public partial class AddCleanCheckFinalCorrections : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>("ActualEndDate", "Contracts", type: "date", schema: "cleancheck", nullable: true);
        migrationBuilder.AddCheckConstraint("CK_Contracts_ActualEnd", "Contracts",
            "\"ActualEndDate\" IS NULL OR (\"Status\" IN (2, 3) AND (\"EndDate\" IS NULL OR \"ActualEndDate\" <= \"EndDate\"))", schema: "cleancheck");
        // Only a documented planned expiry can be backfilled; do not invent a termination date.
        migrationBuilder.Sql("""
            UPDATE cleancheck."Contracts" SET "ActualEndDate" = "EndDate"
            WHERE "Status" = 2 AND "EndDate" <= (CURRENT_TIMESTAMP AT TIME ZONE 'Europe/Berlin')::date;
            """);
        migrationBuilder.AddColumn<DateTime>("ExcusedAtUtc", "CleaningExecutionParticipants", type: "timestamp with time zone", schema: "cleancheck", nullable: true);
        migrationBuilder.AddColumn<string>("ExcusedByUserId", "CleaningExecutionParticipants", type: "text", schema: "cleancheck", nullable: true);
        migrationBuilder.AddColumn<string>("ExcuseReason", "CleaningExecutionParticipants", type: "character varying(500)", maxLength: 500, schema: "cleancheck", nullable: true);
        migrationBuilder.CreateIndex("IX_CleaningParticipants_ExcusedBy", "CleaningExecutionParticipants", "ExcusedByUserId", schema: "cleancheck");
        migrationBuilder.AddForeignKey("FK_CleaningParticipants_ExcusedBy", "CleaningExecutionParticipants", "ExcusedByUserId", "AspNetUsers", principalColumn: "Id", schema: "cleancheck", onDelete: ReferentialAction.SetNull);
        migrationBuilder.AddCheckConstraint("CK_CleaningParticipants_Excuse", "CleaningExecutionParticipants",
            "(\"ExcusedAtUtc\" IS NULL AND \"ExcuseReason\" IS NULL AND \"ExcusedByUserId\" IS NULL) OR (\"ExcusedAtUtc\" IS NOT NULL AND \"SignedAtUtc\" IS NULL AND \"ExcusedAtUtc\" >= \"JoinedAtUtc\" AND \"ExcuseReason\" IS NOT NULL)", schema: "cleancheck");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_CleaningParticipants_Excuse", "CleaningExecutionParticipants", schema: "cleancheck");
        migrationBuilder.DropForeignKey("FK_CleaningParticipants_ExcusedBy", "CleaningExecutionParticipants", schema: "cleancheck");
        migrationBuilder.DropIndex("IX_CleaningParticipants_ExcusedBy", "CleaningExecutionParticipants", schema: "cleancheck");
        migrationBuilder.DropColumn("ExcusedAtUtc", "CleaningExecutionParticipants", schema: "cleancheck");
        migrationBuilder.DropColumn("ExcusedByUserId", "CleaningExecutionParticipants", schema: "cleancheck");
        migrationBuilder.DropColumn("ExcuseReason", "CleaningExecutionParticipants", schema: "cleancheck");
        migrationBuilder.DropCheckConstraint("CK_Contracts_ActualEnd", "Contracts", schema: "cleancheck");
        migrationBuilder.DropColumn("ActualEndDate", "Contracts", schema: "cleancheck");
    }
}
