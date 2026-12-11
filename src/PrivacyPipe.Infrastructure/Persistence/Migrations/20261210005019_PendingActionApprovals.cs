using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PendingActionApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pending_actions",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: true),
                    SiteId = table.Column<string>(type: "character varying(64)", nullable: false),
                    Channel = table.Column<int>(type: "integer", nullable: false),
                    Destination = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Decision = table.Column<int>(type: "integer", nullable: true),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ConsumedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pending_actions", x => x.Id);
                    table.CheckConstraint("ck_pending_action_dates", " \"ExpiresAt\" > \"CreatedAt\" AND (\"Decision\" IS NULL) = (\"ResolvedAt\" IS NULL) AND (\"Decision\" IS NULL OR \"Decision\" IN (1, 2)) AND (\"ResolvedAt\" IS NULL OR (\"ResolvedAt\" >= \"CreatedAt\" AND \"ResolvedAt\" < \"ExpiresAt\")) AND (\"ConsumedAt\" IS NULL OR (\"Decision\" IS NOT NULL AND \"Decision\" = 1 AND \"ConsumedAt\" >= \"ResolvedAt\" AND \"ConsumedAt\" < \"ExpiresAt\")) ");
                    table.CheckConstraint("ck_pending_action_type", " \"Kind\" BETWEEN 1 AND 5 AND (\"Kind\" <> 5 OR \"EvidenceId\" IS NOT NULL) ");
                    table.ForeignKey(
                        name: "FK_pending_actions_attempts_AttemptId_OwnerId_ProfileId",
                        columns: x => new { x.AttemptId, x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "attempts",
                        principalColumns: new[] { "Id", "OwnerId", "ProfileId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pending_actions_broker_sites_SiteId",
                        column: x => x.SiteId,
                        principalSchema: "privacypipe",
                        principalTable: "broker_sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pending_actions_evidence_references_EvidenceId_OwnerId_Prof~",
                        columns: x => new { x.EvidenceId, x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "evidence_references",
                        principalColumns: new[] { "Id", "OwnerId", "ProfileId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pending_actions_synthetic_attempt_plans_AttemptId",
                        column: x => x.AttemptId,
                        principalSchema: "privacypipe",
                        principalTable: "synthetic_attempt_plans",
                        principalColumn: "AttemptId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_pending_actions_AttemptId_ConsumedAt",
                schema: "privacypipe",
                table: "pending_actions",
                columns: new[] { "AttemptId", "ConsumedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_pending_actions_AttemptId_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "pending_actions",
                columns: new[] { "AttemptId", "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_pending_actions_EvidenceId_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "pending_actions",
                columns: new[] { "EvidenceId", "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_pending_actions_OwnerId_CreatedAt",
                schema: "privacypipe",
                table: "pending_actions",
                columns: new[] { "OwnerId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_pending_actions_SiteId",
                schema: "privacypipe",
                table: "pending_actions",
                column: "SiteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pending_actions",
                schema: "privacypipe");
        }
    }
}
