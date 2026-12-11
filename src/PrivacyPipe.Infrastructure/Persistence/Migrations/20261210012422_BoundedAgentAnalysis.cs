using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BoundedAgentAnalysis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_pending_action_type",
                schema: "privacypipe",
                table: "pending_actions");

            migrationBuilder.CreateTable(
                name: "agent_usage",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Reserved = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Recommendation = table.Column<int>(type: "integer", nullable: true),
                    Reason = table.Column<int>(type: "integer", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agent_usage", x => x.Id);
                    table.CheckConstraint("ck_agent_kind", " \"Kind\" IN (1, 2, 4) AND \"Status\" BETWEEN 3 AND 10 ");
                    table.CheckConstraint("ck_agent_proposal", " (\"Recommendation\" IS NOT NULL) = (\"Status\" = 5) AND (\"Reason\" IS NOT NULL) = (\"Status\" = 5) AND (\"Recommendation\" IS NULL OR \"Recommendation\" BETWEEN 1 AND 3) AND (\"Reason\" IS NULL OR \"Reason\" BETWEEN 1 AND 3) ");
                    table.CheckConstraint("ck_agent_reservation", " \"Reserved\" = (\"Status\" <> 4) AND (\"CompletedAt\" IS NULL) = (\"Status\" = 3) ");
                    table.ForeignKey(
                        name: "FK_agent_usage_attempts_AttemptId_OwnerId_ProfileId",
                        columns: x => new { x.AttemptId, x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "attempts",
                        principalColumns: new[] { "Id", "OwnerId", "ProfileId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_agent_usage_synthetic_attempt_plans_AttemptId",
                        column: x => x.AttemptId,
                        principalSchema: "privacypipe",
                        principalTable: "synthetic_attempt_plans",
                        principalColumn: "AttemptId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_pending_action_type",
                schema: "privacypipe",
                table: "pending_actions",
                sql: " \"Kind\" BETWEEN 1 AND 6 AND (\"Kind\" <> 5 OR \"EvidenceId\" IS NOT NULL) ");

            migrationBuilder.CreateIndex(
                name: "IX_agent_usage_AttemptId_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "agent_usage",
                columns: new[] { "AttemptId", "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_agent_usage_OwnerId_ProfileId_RequestedAt",
                schema: "privacypipe",
                table: "agent_usage",
                columns: new[] { "OwnerId", "ProfileId", "RequestedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_agent_usage_Reserved_RequestedAt",
                schema: "privacypipe",
                table: "agent_usage",
                columns: new[] { "Reserved", "RequestedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agent_usage",
                schema: "privacypipe");

            migrationBuilder.DropCheckConstraint(
                name: "ck_pending_action_type",
                schema: "privacypipe",
                table: "pending_actions");

            migrationBuilder.AddCheckConstraint(
                name: "ck_pending_action_type",
                schema: "privacypipe",
                table: "pending_actions",
                sql: " \"Kind\" BETWEEN 1 AND 5 AND (\"Kind\" <> 5 OR \"EvidenceId\" IS NOT NULL) ");
        }
    }
}
