using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations;

public partial class AddCleanCheckEvaluations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(name: "SiteEvaluations", schema: "cleancheck",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                CompanyId = table.Column<int>(type: "integer", nullable: false),
                LocationId = table.Column<int>(type: "integer", nullable: false),
                CustomerUserId = table.Column<string>(type: "text", nullable: true),
                Kind = table.Column<int>(type: "integer", nullable: false),
                PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                PeriodEnd = table.Column<DateOnly>(type: "date", nullable: false),
                Stars = table.Column<int>(type: "integer", nullable: false),
                CleanlinessStars = table.Column<int>(type: "integer", nullable: true),
                ThoroughnessStars = table.Column<int>(type: "integer", nullable: true),
                ChecklistStars = table.Column<int>(type: "integer", nullable: true),
                Comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                PublicComment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                Publication = table.Column<int>(type: "integer", nullable: false),
                SubmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                PublishedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                Revision = table.Column<int>(type: "integer", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SiteEvaluations", x => x.Id);
                table.CheckConstraint("CK_SiteEvaluations_Stars", "\"Stars\" BETWEEN 1 AND 5 AND ((\"Kind\" = 0 AND \"CleanlinessStars\" IS NULL AND \"ThoroughnessStars\" IS NULL AND \"ChecklistStars\" IS NULL) OR (\"Kind\" = 1 AND \"CleanlinessStars\" IS NOT NULL AND \"CleanlinessStars\" BETWEEN 1 AND 5 AND \"ThoroughnessStars\" IS NOT NULL AND \"ThoroughnessStars\" BETWEEN 1 AND 5 AND \"ChecklistStars\" IS NOT NULL AND \"ChecklistStars\" BETWEEN 1 AND 5))");
                table.CheckConstraint("CK_SiteEvaluations_Period", "(\"Kind\" = 0 AND EXTRACT(ISODOW FROM \"PeriodStart\") = 1 AND \"PeriodEnd\" = \"PeriodStart\" + 6) OR (\"Kind\" = 1 AND EXTRACT(DAY FROM \"PeriodStart\") = 1 AND \"PeriodEnd\" = (\"PeriodStart\" + INTERVAL '1 month' - INTERVAL '1 day')::date)");
                table.CheckConstraint("CK_SiteEvaluations_Publication", "\"Publication\" BETWEEN 0 AND 3 AND ((\"Kind\" = 0 AND \"Publication\" = 0) OR \"Kind\" = 1) AND ((\"Publication\" = 2 AND \"PublishedAtUtc\" IS NOT NULL) OR (\"Publication\" <> 2 AND \"PublishedAtUtc\" IS NULL)) AND (\"Publication\" IN (1,2) OR \"PublicComment\" IS NULL)");
                table.CheckConstraint("CK_SiteEvaluations_Revision", "\"Revision\" > 0");
                table.ForeignKey("FK_SiteEvaluations_Location", x => new { x.CompanyId, x.LocationId }, principalSchema: "cleancheck", principalTable: "CleaningLocations", principalColumns: new[] { "CompanyId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_SiteEvaluations_Customer", x => x.CustomerUserId, principalTable: "AspNetUsers", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_SiteEvaluations_CustomerUserId", "SiteEvaluations", new[] { "CustomerUserId" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_SiteEvaluations_Site_Period", "SiteEvaluations", new[] { "CompanyId", "LocationId", "Kind", "PeriodStart" }, schema: "cleancheck", unique: true);
        migrationBuilder.CreateIndex("IX_SiteEvaluations_Site_History", "SiteEvaluations", new[] { "CompanyId", "LocationId", "PeriodStart", "Id" }, schema: "cleancheck", unique: false);
        migrationBuilder.CreateIndex("IX_SiteEvaluations_Public", "SiteEvaluations", new[] { "PublishedAtUtc", "Id" }, schema: "cleancheck", unique: false, filter: "\"Publication\" = 2 AND \"CustomerUserId\" IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "SiteEvaluations", schema: "cleancheck");
    }
}
