using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCleanCheckContracts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Contracts",
                schema: "cleancheck",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    ContractNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contracts", x => x.Id);
                    table.UniqueConstraint("AK_Contracts_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Contracts_DateRange", "\"EndDate\" IS NULL OR \"EndDate\" >= \"StartDate\"");
                    table.CheckConstraint("CK_Contracts_Status", "\"Status\" IN (0, 1, 2, 3)");
                    table.ForeignKey(
                        name: "FK_Contracts_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "cleancheck",
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContractLocations",
                schema: "cleancheck",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    ContractId = table.Column<int>(type: "integer", nullable: false),
                    LocationId = table.Column<int>(type: "integer", nullable: false),
                    AgreedMonthlyRevenue = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractLocations", x => x.Id);
                    table.UniqueConstraint("AK_ContractLocations_ContractId_Id", x => new { x.ContractId, x.Id });
                    table.CheckConstraint("CK_ContractLocations_DateRange", "\"EndDate\" IS NULL OR \"EndDate\" >= \"StartDate\"");
                    table.CheckConstraint("CK_ContractLocations_Revenue", "\"AgreedMonthlyRevenue\" >= 0");
                    table.ForeignKey(
                        name: "FK_ContractLocations_CleaningLocations_CompanyId_LocationId",
                        columns: x => new { x.CompanyId, x.LocationId },
                        principalSchema: "cleancheck",
                        principalTable: "CleaningLocations",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractLocations_Contracts_CompanyId_ContractId",
                        columns: x => new { x.CompanyId, x.ContractId },
                        principalSchema: "cleancheck",
                        principalTable: "Contracts",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContractMonths",
                schema: "cleancheck",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ContractId = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedByUserId = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractMonths", x => x.Id);
                    table.UniqueConstraint("AK_ContractMonths_ContractId_Id", x => new { x.ContractId, x.Id });
                    table.CheckConstraint("CK_ContractMonths_ClosingState", "(\r\n    \"Status\" = 0\r\n    AND \"ClosedAtUtc\" IS NULL\r\n    AND \"ClosedByUserId\" IS NULL\r\n)\r\nOR\r\n(\r\n    \"Status\" = 1\r\n    AND \"ClosedAtUtc\" IS NOT NULL\r\n)");
                    table.CheckConstraint("CK_ContractMonths_FirstDayOfMonth", "EXTRACT(DAY FROM \"Month\") = 1");
                    table.CheckConstraint("CK_ContractMonths_Status", "\"Status\" IN (0, 1)");
                    table.ForeignKey(
                        name: "FK_ContractMonths_AspNetUsers_ClosedByUserId",
                        column: x => x.ClosedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ContractMonths_Contracts_ContractId",
                        column: x => x.ContractId,
                        principalSchema: "cleancheck",
                        principalTable: "Contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContractLocationMonths",
                schema: "cleancheck",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ContractId = table.Column<int>(type: "integer", nullable: false),
                    ContractMonthId = table.Column<int>(type: "integer", nullable: false),
                    ContractLocationId = table.Column<int>(type: "integer", nullable: false),
                    RevenueNet = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    EmployeeCosts = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    EmployerCosts = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    MaterialCosts = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    TransportCosts = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    OtherAllocatedCosts = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractLocationMonths", x => x.Id);
                    table.CheckConstraint("CK_ContractLocationMonths_NonNegativeAmounts", "\"RevenueNet\" >= 0\r\nAND \"EmployeeCosts\" >= 0\r\nAND \"EmployerCosts\" >= 0\r\nAND \"MaterialCosts\" >= 0\r\nAND \"TransportCosts\" >= 0\r\nAND \"OtherAllocatedCosts\" >= 0");
                    table.ForeignKey(
                        name: "FK_ContractLocationMonths_ContractLocations_ContractId_Contrac~",
                        columns: x => new { x.ContractId, x.ContractLocationId },
                        principalSchema: "cleancheck",
                        principalTable: "ContractLocations",
                        principalColumns: new[] { "ContractId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractLocationMonths_ContractMonths_ContractId_ContractMo~",
                        columns: x => new { x.ContractId, x.ContractMonthId },
                        principalSchema: "cleancheck",
                        principalTable: "ContractMonths",
                        principalColumns: new[] { "ContractId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContractLocationMonths_ContractId_ContractLocationId",
                schema: "cleancheck",
                table: "ContractLocationMonths",
                columns: new[] { "ContractId", "ContractLocationId" });

            migrationBuilder.CreateIndex(
                name: "IX_ContractLocationMonths_ContractId_ContractMonthId",
                schema: "cleancheck",
                table: "ContractLocationMonths",
                columns: new[] { "ContractId", "ContractMonthId" });

            migrationBuilder.CreateIndex(
                name: "IX_ContractLocationMonths_ContractMonthId_ContractLocationId",
                schema: "cleancheck",
                table: "ContractLocationMonths",
                columns: new[] { "ContractMonthId", "ContractLocationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContractLocations_CompanyId_ContractId",
                schema: "cleancheck",
                table: "ContractLocations",
                columns: new[] { "CompanyId", "ContractId" });

            migrationBuilder.CreateIndex(
                name: "IX_ContractLocations_CompanyId_LocationId",
                schema: "cleancheck",
                table: "ContractLocations",
                columns: new[] { "CompanyId", "LocationId" });

            migrationBuilder.CreateIndex(
                name: "IX_ContractLocations_ContractId_LocationId",
                schema: "cleancheck",
                table: "ContractLocations",
                columns: new[] { "ContractId", "LocationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContractMonths_ClosedByUserId",
                schema: "cleancheck",
                table: "ContractMonths",
                column: "ClosedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractMonths_ContractId_Month",
                schema: "cleancheck",
                table: "ContractMonths",
                columns: new[] { "ContractId", "Month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_CompanyId_Status_StartDate_Id",
                schema: "cleancheck",
                table: "Contracts",
                columns: new[] { "CompanyId", "Status", "StartDate", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_ContractNumber",
                schema: "cleancheck",
                table: "Contracts",
                column: "ContractNumber",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContractLocationMonths",
                schema: "cleancheck");

            migrationBuilder.DropTable(
                name: "ContractLocations",
                schema: "cleancheck");

            migrationBuilder.DropTable(
                name: "ContractMonths",
                schema: "cleancheck");

            migrationBuilder.DropTable(
                name: "Contracts",
                schema: "cleancheck");
        }
    }
}
