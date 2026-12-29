using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations;

public partial class AddCleanCheckMonthlyOperations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(name: "SiteMonthlyReports", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                CompanyId = table.Column<int>(type: "integer", nullable: false),
                LocationId = table.Column<int>(type: "integer", nullable: false),
                Month = table.Column<DateOnly>(type: "date", nullable: false),
                SnapshotJson = table.Column<string>(type: "text", nullable: false),
                Pdf = table.Column<byte[]>(type: "bytea", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedByUserId = table.Column<string>(type: "text", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SiteMonthlyReports", x => x.Id);
                table.CheckConstraint("CK_SiteMonthlyReports_Month", "EXTRACT(DAY FROM \"Month\") = 1");
                table.CheckConstraint("CK_SiteMonthlyReports_Size", "octet_length(\"Pdf\") BETWEEN 5 AND 5000000");
                table.ForeignKey("FK_SiteMonthlyReports_Location", x => new { x.CompanyId, x.LocationId }, principalSchema: "cleancheck", principalTable: "CleaningLocations", principalColumns: new[] { "CompanyId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_SiteMonthlyReports_Creator", x => x.CreatedByUserId, principalTable: "AspNetUsers", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_SiteMonthlyReports_Site_Month", "SiteMonthlyReports", new[] { "CompanyId", "LocationId", "Month" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_SiteMonthlyReports_Creator", "SiteMonthlyReports", new[] { "CreatedByUserId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateTable(name: "ReportEmailPreferences", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                CompanyCustomerId = table.Column<int>(type: "integer", nullable: false),
                Enabled = table.Column<bool>(type: "boolean", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReportEmailPreferences", x => x.Id);
                table.ForeignKey("FK_ReportEmailPreferences_Customer", x => x.CompanyCustomerId, principalSchema: "cleancheck", principalTable: "CompanyCustomers", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_ReportEmailPreferences_Customer", "ReportEmailPreferences", new[] { "CompanyCustomerId" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateTable(name: "ReportEmailDeliveries", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ReportId = table.Column<int>(type: "integer", nullable: false),
                CompanyCustomerId = table.Column<int>(type: "integer", nullable: false),
                JobId = table.Column<Guid>(type: "uuid", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReportEmailDeliveries", x => x.Id);
                table.ForeignKey("FK_ReportEmailDeliveries_Report", x => x.ReportId, principalSchema: "cleancheck", principalTable: "SiteMonthlyReports", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_ReportEmailDeliveries_Customer", x => x.CompanyCustomerId, principalSchema: "cleancheck", principalTable: "CompanyCustomers", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_ReportEmailDeliveries_Report_Customer", "ReportEmailDeliveries", new[] { "ReportId", "CompanyCustomerId" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_ReportEmailDeliveries_Job", "ReportEmailDeliveries", new[] { "JobId" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_ReportEmailDeliveries_Customer", "ReportEmailDeliveries", new[] { "CompanyCustomerId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateTable(name: "MonthlyBonuses", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                FinanceId = table.Column<int>(type: "integer", nullable: false),
                ReportId = table.Column<int>(type: "integer", nullable: false),
                MaximumCents = table.Column<long>(type: "bigint", nullable: false),
                AwardedCents = table.Column<long>(type: "bigint", nullable: false),
                QualityBasisPoints = table.Column<int>(type: "integer", nullable: false),
                ScheduledDays = table.Column<int>(type: "integer", nullable: false),
                CompletedDays = table.Column<int>(type: "integer", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedByUserId = table.Column<string>(type: "text", nullable: true),
                ApprovedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                ApprovedByUserId = table.Column<string>(type: "text", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MonthlyBonuses", x => x.Id);
                table.CheckConstraint("CK_MonthlyBonuses_Range", "\"MaximumCents\" >= 0 AND \"AwardedCents\" BETWEEN 0 AND \"MaximumCents\" AND \"QualityBasisPoints\" BETWEEN 0 AND 10000 AND \"ScheduledDays\" > 0 AND \"CompletedDays\" BETWEEN 0 AND \"ScheduledDays\"");
                table.ForeignKey("FK_MonthlyBonuses_Finance", x => x.FinanceId, principalSchema: "cleancheck", principalTable: "ContractLocationMonths", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_MonthlyBonuses_Report", x => x.ReportId, principalSchema: "cleancheck", principalTable: "SiteMonthlyReports", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_MonthlyBonuses_Creator", x => x.CreatedByUserId, principalTable: "AspNetUsers", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
                table.ForeignKey("FK_MonthlyBonuses_Approver", x => x.ApprovedByUserId, principalTable: "AspNetUsers", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_MonthlyBonuses_Finance", "MonthlyBonuses", new[] { "FinanceId" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_MonthlyBonuses_Report", "MonthlyBonuses", new[] { "ReportId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_MonthlyBonuses_Creator", "MonthlyBonuses", new[] { "CreatedByUserId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_MonthlyBonuses_Approver", "MonthlyBonuses", new[] { "ApprovedByUserId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateTable(name: "MonthlyBonusShares", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                BonusId = table.Column<int>(type: "integer", nullable: false),
                ParticipantId = table.Column<int>(type: "integer", nullable: false),
                AmountCents = table.Column<long>(type: "bigint", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MonthlyBonusShares", x => x.Id);
                table.CheckConstraint("CK_MonthlyBonusShares_Amount", "\"AmountCents\" >= 0");
                table.ForeignKey("FK_MonthlyBonusShares_Bonus", x => x.BonusId, principalSchema: "cleancheck", principalTable: "MonthlyBonuses", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_MonthlyBonusShares_Participant", x => x.ParticipantId, principalSchema: "cleancheck", principalTable: "CleaningExecutionParticipants", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("IX_MonthlyBonusShares_Bonus_Participant", "MonthlyBonusShares", new[] { "BonusId", "ParticipantId" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_MonthlyBonusShares_Participant", "MonthlyBonusShares", new[] { "ParticipantId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateTable(name: "CleanCheckNotifications", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                RecipientUserId = table.Column<string>(type: "text", nullable: false),
                RecipientRole = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                CompanyId = table.Column<int>(type: "integer", nullable: false),
                LocationId = table.Column<int>(type: "integer", nullable: false),
                EventKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Message = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                ReadAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CleanCheckNotifications", x => x.Id);
                table.CheckConstraint("CK_CleanCheckNotifications_Time", "\"ReadAtUtc\" IS NULL OR \"ReadAtUtc\" >= \"CreatedAtUtc\"");
                table.ForeignKey("FK_CleanCheckNotifications_Recipient", x => x.RecipientUserId, principalTable: "AspNetUsers", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_CleanCheckNotifications_Location", x => new { x.CompanyId, x.LocationId }, principalSchema: "cleancheck", principalTable: "CleaningLocations", principalColumns: new[] { "CompanyId", "Id" }, onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("IX_CleanCheckNotifications_Recipient_Event", "CleanCheckNotifications", new[] { "RecipientUserId", "EventKey" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_CleanCheckNotifications_Recipient_Date", "CleanCheckNotifications", new[] { "RecipientUserId", "CreatedAtUtc", "Id" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_CleanCheckNotifications_Location", "CleanCheckNotifications", new[] { "CompanyId", "LocationId" }, schema: "cleancheck", unique: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "CleanCheckNotifications", schema: "cleancheck");
        migrationBuilder.DropTable(name: "MonthlyBonusShares", schema: "cleancheck");
        migrationBuilder.DropTable(name: "MonthlyBonuses", schema: "cleancheck");
        migrationBuilder.DropTable(name: "ReportEmailDeliveries", schema: "cleancheck");
        migrationBuilder.DropTable(name: "ReportEmailPreferences", schema: "cleancheck");
        migrationBuilder.DropTable(name: "SiteMonthlyReports", schema: "cleancheck");
    }
}
