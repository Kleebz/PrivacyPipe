using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OutlookFixtureMailbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "outlook_fixture_mailboxes",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    FixtureAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    ProtectedCredentials = table.Column<byte[]>(type: "bytea", nullable: true),
                    ProtectedCursor = table.Column<byte[]>(type: "bytea", nullable: true),
                    ProtectedPendingCursor = table.Column<byte[]>(type: "bytea", nullable: true),
                    CursorRevision = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outlook_fixture_mailboxes", x => x.Id);
                    table.CheckConstraint("ck_outlook_mailbox_credentials", " (\"State\" IN (2, 4)) = (\"ProtectedCredentials\" IS NOT NULL) ");
                    table.CheckConstraint("ck_outlook_mailbox_state", " \"State\" BETWEEN 1 AND 5 AND \"Kind\" IN (1, 2) AND \"CursorRevision\" >= 0 ");
                });

            migrationBuilder.CreateTable(
                name: "outlook_fixture_submissions",
                schema: "privacypipe",
                columns: table => new
                {
                    ActionId = table.Column<Guid>(type: "uuid", nullable: false),
                    MailboxId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProtectedReceipt = table.Column<byte[]>(type: "bytea", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outlook_fixture_submissions", x => x.ActionId);
                    table.CheckConstraint("ck_outlook_receipt", " \"Status\" BETWEEN 1 AND 8 AND (\"Status\" = 1) = (\"ProtectedReceipt\" IS NOT NULL) ");
                    table.ForeignKey(
                        name: "FK_outlook_fixture_submissions_action_intents_ActionId",
                        column: x => x.ActionId,
                        principalSchema: "privacypipe",
                        principalTable: "action_intents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outlook_fixture_submissions_outlook_fixture_mailboxes_Mailb~",
                        column: x => x.MailboxId,
                        principalSchema: "privacypipe",
                        principalTable: "outlook_fixture_mailboxes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_outlook_fixture_mailboxes_OwnerId_FixtureAccountId",
                schema: "privacypipe",
                table: "outlook_fixture_mailboxes",
                columns: new[] { "OwnerId", "FixtureAccountId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outlook_fixture_submissions_MailboxId",
                schema: "privacypipe",
                table: "outlook_fixture_submissions",
                column: "MailboxId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "outlook_fixture_submissions",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "outlook_fixture_mailboxes",
                schema: "privacypipe");
        }
    }
}
