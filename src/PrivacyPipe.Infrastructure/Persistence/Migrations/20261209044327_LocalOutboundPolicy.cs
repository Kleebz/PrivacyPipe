using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LocalOutboundPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "attempt_contact_controls",
                schema: "privacypipe",
                columns: table => new
                {
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Paused = table.Column<bool>(type: "boolean", nullable: false),
                    Stopped = table.Column<bool>(type: "boolean", nullable: false),
                    InquiryApproved = table.Column<bool>(type: "boolean", nullable: false),
                    DisclosureApproved = table.Column<bool>(type: "boolean", nullable: false),
                    ApprovalProfileVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    AcknowledgedDeadline = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attempt_contact_controls", x => x.AttemptId);
                    table.ForeignKey(
                        name: "FK_attempt_contact_controls_attempts_AttemptId",
                        column: x => x.AttemptId,
                        principalSchema: "privacypipe",
                        principalTable: "attempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "policy_decisions",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<string>(type: "text", nullable: true),
                    SiteId = table.Column<string>(type: "text", nullable: false),
                    Channel = table.Column<int>(type: "integer", nullable: false),
                    Purpose = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<int>(type: "integer", nullable: false),
                    EvaluatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SensitiveDisclosure = table.Column<bool>(type: "boolean", nullable: false),
                    DryRun = table.Column<bool>(type: "boolean", nullable: false),
                    Reserved = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_policy_decisions", x => x.Id);
                    table.CheckConstraint("ck_policy_simulation_reservation", " NOT \"Reserved\" OR (\"DryRun\" AND \"Reason\" = 1 AND \"OrganizationId\" IS NOT NULL) ");
                });

            migrationBuilder.CreateTable(
                name: "policy_pauses",
                schema: "privacypipe",
                columns: table => new
                {
                    Target = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Paused = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_policy_pauses", x => x.Target);
                });

            migrationBuilder.InsertData(
                schema: "privacypipe",
                table: "policy_pauses",
                columns: new[] { "Target", "Paused" },
                values: new object[] { "", false });

            migrationBuilder.CreateIndex(
                name: "IX_policy_decisions_AttemptId_Reserved",
                schema: "privacypipe",
                table: "policy_decisions",
                columns: new[] { "AttemptId", "Reserved" });

            migrationBuilder.CreateIndex(
                name: "IX_policy_decisions_Reserved_EvaluatedAt",
                schema: "privacypipe",
                table: "policy_decisions",
                columns: new[] { "Reserved", "EvaluatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "attempt_contact_controls",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "policy_decisions",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "policy_pauses",
                schema: "privacypipe");
        }
    }
}
