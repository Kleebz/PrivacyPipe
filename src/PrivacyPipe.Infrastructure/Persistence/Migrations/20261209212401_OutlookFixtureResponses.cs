using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OutlookFixtureResponses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_outlook_fixture_submissions_MailboxId",
                schema: "privacypipe",
                table: "outlook_fixture_submissions");

            migrationBuilder.AddColumn<string>(
                name: "ReceiptMessageKey",
                schema: "privacypipe",
                table: "outlook_fixture_submissions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "outlook_fixture_incoming",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MailboxId = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Disposition = table.Column<int>(type: "integer", nullable: false),
                    Classification = table.Column<int>(type: "integer", nullable: true),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outlook_fixture_incoming", x => x.Id);
                    table.CheckConstraint("ck_outlook_incoming_disposition", " \"Disposition\" BETWEEN 1 AND 6 AND (\"Classification\" IS NULL OR \"Classification\" BETWEEN 1 AND 8) ");
                    table.CheckConstraint("ck_outlook_incoming_evidence", " (\"Disposition\" IN (4, 5, 6)) = (\"EvidenceId\" IS NOT NULL) AND (\"ActionId\" IS NOT NULL OR \"Disposition\" = 1) ");
                    table.ForeignKey(
                        name: "FK_outlook_fixture_incoming_evidence_references_EvidenceId",
                        column: x => x.EvidenceId,
                        principalSchema: "privacypipe",
                        principalTable: "evidence_references",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outlook_fixture_incoming_outlook_fixture_mailboxes_MailboxId",
                        column: x => x.MailboxId,
                        principalSchema: "privacypipe",
                        principalTable: "outlook_fixture_mailboxes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outlook_fixture_incoming_outlook_fixture_submissions_Action~",
                        column: x => x.ActionId,
                        principalSchema: "privacypipe",
                        principalTable: "outlook_fixture_submissions",
                        principalColumn: "ActionId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_outlook_fixture_submissions_MailboxId_ReceiptMessageKey",
                schema: "privacypipe",
                table: "outlook_fixture_submissions",
                columns: new[] { "MailboxId", "ReceiptMessageKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outlook_fixture_incoming_ActionId",
                schema: "privacypipe",
                table: "outlook_fixture_incoming",
                column: "ActionId");

            migrationBuilder.CreateIndex(
                name: "IX_outlook_fixture_incoming_EvidenceId",
                schema: "privacypipe",
                table: "outlook_fixture_incoming",
                column: "EvidenceId");

            migrationBuilder.CreateIndex(
                name: "IX_outlook_fixture_incoming_MailboxId_MessageKey",
                schema: "privacypipe",
                table: "outlook_fixture_incoming",
                columns: new[] { "MailboxId", "MessageKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "outlook_fixture_incoming",
                schema: "privacypipe");

            migrationBuilder.DropIndex(
                name: "IX_outlook_fixture_submissions_MailboxId_ReceiptMessageKey",
                schema: "privacypipe",
                table: "outlook_fixture_submissions");

            migrationBuilder.DropColumn(
                name: "ReceiptMessageKey",
                schema: "privacypipe",
                table: "outlook_fixture_submissions");

            migrationBuilder.CreateIndex(
                name: "IX_outlook_fixture_submissions_MailboxId",
                schema: "privacypipe",
                table: "outlook_fixture_submissions",
                column: "MailboxId");
        }
    }
}
