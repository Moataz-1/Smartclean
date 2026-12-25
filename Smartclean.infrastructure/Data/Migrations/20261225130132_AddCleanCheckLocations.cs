using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCleanCheckLocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_CompanyCustomers_CompanyId_Id",
                schema: "cleancheck",
                table: "CompanyCustomers",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateTable(
                name: "CleaningLocations",
                schema: "cleancheck",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Street = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    HouseNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ZipCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    City = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    AreaInSquareMeters = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CleaningLocations", x => x.Id);
                    table.UniqueConstraint("AK_CleaningLocations_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_CleaningLocations_AreaInSquareMeters_Positive", "\"AreaInSquareMeters\" IS NULL OR \"AreaInSquareMeters\" > 0");
                    table.ForeignKey(
                        name: "FK_CleaningLocations_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "cleancheck",
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CustomerLocationAccess",
                schema: "cleancheck",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    CompanyCustomerId = table.Column<int>(type: "integer", nullable: false),
                    LocationId = table.Column<int>(type: "integer", nullable: false),
                    GrantedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerLocationAccess", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerLocationAccess_CleaningLocations_CompanyId_Location~",
                        columns: x => new { x.CompanyId, x.LocationId },
                        principalSchema: "cleancheck",
                        principalTable: "CleaningLocations",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerLocationAccess_CompanyCustomers_CompanyId_CompanyCu~",
                        columns: x => new { x.CompanyId, x.CompanyCustomerId },
                        principalSchema: "cleancheck",
                        principalTable: "CompanyCustomers",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CleaningLocations_CompanyId_IsActive_Name_Id",
                schema: "cleancheck",
                table: "CleaningLocations",
                columns: new[] { "CompanyId", "IsActive", "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CleaningLocations_CompanyId_Name_Id",
                schema: "cleancheck",
                table: "CleaningLocations",
                columns: new[] { "CompanyId", "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerLocationAccess_CompanyCustomerId_LocationId",
                schema: "cleancheck",
                table: "CustomerLocationAccess",
                columns: new[] { "CompanyCustomerId", "LocationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerLocationAccess_CompanyId_CompanyCustomerId",
                schema: "cleancheck",
                table: "CustomerLocationAccess",
                columns: new[] { "CompanyId", "CompanyCustomerId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerLocationAccess_CompanyId_LocationId",
                schema: "cleancheck",
                table: "CustomerLocationAccess",
                columns: new[] { "CompanyId", "LocationId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerLocationAccess",
                schema: "cleancheck");

            migrationBuilder.DropTable(
                name: "CleaningLocations",
                schema: "cleancheck");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_CompanyCustomers_CompanyId_Id",
                schema: "cleancheck",
                table: "CompanyCustomers");
        }
    }
}
