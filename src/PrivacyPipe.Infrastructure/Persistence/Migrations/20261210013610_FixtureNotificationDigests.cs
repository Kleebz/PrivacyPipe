using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FixtureNotificationDigests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_pending_actions_Id_OwnerId",
                schema: "privacypipe",
                table: "pending_actions",
                columns: new[] { "Id", "OwnerId" });

            migrationBuilder.CreateTable(
                name: "fixture_notification_digests",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    PeriodKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PendingActions = table.Column<int>(type: "integer", nullable: false),
                    ExpiringActions = table.Column<int>(type: "integer", nullable: false),
                    Removed = table.Column<int>(type: "integer", nullable: false),
                    NoRecord = table.Column<int>(type: "integer", nullable: false),
                    OtherClosed = table.Column<int>(type: "integer", nullable: false),
                    EscalationReviewCases = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fixture_notification_digests", x => x.Id);
                    table.UniqueConstraint("AK_fixture_notification_digests_Id_OwnerId", x => new { x.Id, x.OwnerId });
                    table.CheckConstraint("ck_digest_counts", " \"PendingActions\" >= 0 AND \"ExpiringActions\" BETWEEN 0 AND \"PendingActions\" AND \"Removed\" >= 0 AND \"NoRecord\" >= 0 AND \"OtherClosed\" >= 0 AND \"EscalationReviewCases\" >= 0 ");
                    table.CheckConstraint("ck_digest_state", " \"Kind\" BETWEEN 1 AND 3 AND \"State\" BETWEEN 1 AND 4 AND (\"State\" = 1) = (\"CompletedAt\" IS NULL) ");
                });

            migrationBuilder.CreateTable(
                name: "fixture_notification_settings",
                schema: "privacypipe",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    FixtureRecipient = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    TimeZoneId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DailyMinute = table.Column<int>(type: "integer", nullable: false),
                    WeeklyDay = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fixture_notification_settings", x => x.OwnerId);
                    table.CheckConstraint("ck_notification_calendar", " \"DailyMinute\" BETWEEN 0 AND 1439 AND \"WeeklyDay\" BETWEEN 0 AND 6 ");
                });

            migrationBuilder.CreateTable(
                name: "fixture_notification_urgency",
                schema: "privacypipe",
                columns: table => new
                {
                    ActionId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    DigestId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fixture_notification_urgency", x => x.ActionId);
                    table.ForeignKey(
                        name: "FK_fixture_notification_urgency_fixture_notification_digests_D~",
                        columns: x => new { x.DigestId, x.OwnerId },
                        principalSchema: "privacypipe",
                        principalTable: "fixture_notification_digests",
                        principalColumns: new[] { "Id", "OwnerId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fixture_notification_urgency_pending_actions_ActionId_Owner~",
                        columns: x => new { x.ActionId, x.OwnerId },
                        principalSchema: "privacypipe",
                        principalTable: "pending_actions",
                        principalColumns: new[] { "Id", "OwnerId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fixture_notification_digests_OwnerId_Kind_PeriodKey",
                schema: "privacypipe",
                table: "fixture_notification_digests",
                columns: new[] { "OwnerId", "Kind", "PeriodKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fixture_notification_urgency_ActionId_OwnerId",
                schema: "privacypipe",
                table: "fixture_notification_urgency",
                columns: new[] { "ActionId", "OwnerId" });

            migrationBuilder.CreateIndex(
                name: "IX_fixture_notification_urgency_DigestId_OwnerId",
                schema: "privacypipe",
                table: "fixture_notification_urgency",
                columns: new[] { "DigestId", "OwnerId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "fixture_notification_settings",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "fixture_notification_urgency",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "fixture_notification_digests",
                schema: "privacypipe");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_pending_actions_Id_OwnerId",
                schema: "privacypipe",
                table: "pending_actions");
        }
    }
}
