using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations;

public partial class AddEmailAgent : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
            migrationBuilder.EnsureSchema(name: "emailagent");

            migrationBuilder.CreateTable(
                name: "MailboxCheckpoints",
                schema: "emailagent",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UidValidity = table.Column<long>(type: "bigint", nullable: false),
                    LastUid = table.Column<long>(type: "bigint", nullable: false),
                    InitializedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MailboxCheckpoints", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DailyQuota",
                schema: "emailagent",
                columns: table => new
                {
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Requests = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyQuota", x => x.Day);
                });

            migrationBuilder.CreateTable(
                name: "Messages",
                schema: "emailagent",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MailboxId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UidValidity = table.Column<long>(type: "bigint", nullable: false),
                    Uid = table.Column<long>(type: "bigint", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Stage = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Header = table.Column<byte[]>(type: "bytea", nullable: true),
                    Original = table.Column<byte[]>(type: "bytea", nullable: true),
                    Preview = table.Column<byte[]>(type: "bytea", nullable: true),
                    ApprovedInput = table.Column<byte[]>(type: "bytea", nullable: true),
                    Result = table.Column<byte[]>(type: "bytea", nullable: true),
                    Draft = table.Column<byte[]>(type: "bytea", nullable: true),
                    Category = table.Column<int>(type: "integer", nullable: false),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    ExplicitDueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ReplyRequired = table.Column<bool>(type: "boolean", nullable: true),
                    IsRead = table.Column<bool>(type: "boolean", nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ReviewedBy = table.Column<string>(type: "text", nullable: true),
                    SentBy = table.Column<string>(type: "text", nullable: true),
                    SentAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Messages", x => x.Id);
                    table.ForeignKey(name: "FK_Messages_MailboxCheckpoints_MailboxId", column: x => x.MailboxId, principalSchema: "emailagent", principalTable: "MailboxCheckpoints", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                });
            migrationBuilder.CreateIndex(name: "IX_Messages_MailboxId_UidValidity_Uid", schema: "emailagent", table: "Messages", columns: new[] { "MailboxId", "UidValidity", "Uid" }, unique: true);
            migrationBuilder.CreateIndex(name: "IX_Messages_Stage_UpdatedAtUtc", schema: "emailagent", table: "Messages", columns: new[] { "Stage", "UpdatedAtUtc" });
            migrationBuilder.CreateIndex(name: "IX_Messages_ReceivedAtUtc_Id", schema: "emailagent", table: "Messages", columns: new[] { "ReceivedAtUtc", "Id" });
            migrationBuilder.CreateIndex(name: "IX_Messages_Category_ReceivedAtUtc_Id", schema: "emailagent", table: "Messages", columns: new[] { "Category", "ReceivedAtUtc", "Id" });
            migrationBuilder.CreateIndex(name: "IX_Messages_ExplicitDueDate_Id", schema: "emailagent", table: "Messages", columns: new[] { "ExplicitDueDate", "Id" });

            migrationBuilder.CreateTable(
                name: "Attachments",
                schema: "emailagent",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Content = table.Column<byte[]>(type: "bytea", nullable: true),
                    Metadata = table.Column<byte[]>(type: "bytea", nullable: false),
                    Size = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attachments", x => x.Id);
                    table.ForeignKey(name: "FK_Attachments_Messages_MessageId", column: x => x.MessageId, principalSchema: "emailagent", principalTable: "Messages", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex(name: "IX_Attachments_MessageId", schema: "emailagent", table: "Attachments", column: "MessageId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
            migrationBuilder.DropTable(name: "Attachments", schema: "emailagent");
            migrationBuilder.DropTable(name: "Messages", schema: "emailagent");
            migrationBuilder.DropTable(name: "DailyQuota", schema: "emailagent");
            migrationBuilder.DropTable(name: "MailboxCheckpoints", schema: "emailagent");
    }
}
