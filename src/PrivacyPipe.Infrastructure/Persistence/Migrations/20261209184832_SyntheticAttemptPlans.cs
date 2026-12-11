using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SyntheticAttemptPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "synthetic_attempt_plans",
                schema: "privacypipe",
                columns: table => new
                {
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<string>(type: "character varying(64)", nullable: false),
                    Channel = table.Column<int>(type: "integer", nullable: false),
                    PayloadId = table.Column<Guid>(type: "uuid", nullable: false),
                    SimulateUncertainty = table.Column<bool>(type: "boolean", nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_synthetic_attempt_plans", x => x.AttemptId);
                    table.ForeignKey(
                        name: "FK_synthetic_attempt_plans_attempts_AttemptId_OwnerId_ProfileId",
                        columns: x => new { x.AttemptId, x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "attempts",
                        principalColumns: new[] { "Id", "OwnerId", "ProfileId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_synthetic_attempt_plans_broker_sites_SiteId",
                        column: x => x.SiteId,
                        principalSchema: "privacypipe",
                        principalTable: "broker_sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_synthetic_attempt_plans_evidence_references_PayloadId",
                        column: x => x.PayloadId,
                        principalSchema: "privacypipe",
                        principalTable: "evidence_references",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "synthetic_attempt_events",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: true),
                    QueuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_synthetic_attempt_events", x => x.Id);
                    table.CheckConstraint("ck_synthetic_event_kind", " \"Kind\" BETWEEN 1 AND 9 AND \"Sequence\" > 0 ");
                    table.ForeignKey(
                        name: "FK_synthetic_attempt_events_evidence_references_EvidenceId",
                        column: x => x.EvidenceId,
                        principalSchema: "privacypipe",
                        principalTable: "evidence_references",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_synthetic_attempt_events_synthetic_attempt_plans_AttemptId",
                        column: x => x.AttemptId,
                        principalSchema: "privacypipe",
                        principalTable: "synthetic_attempt_plans",
                        principalColumn: "AttemptId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_synthetic_attempt_events_AttemptId_ProcessedAt_Sequence",
                schema: "privacypipe",
                table: "synthetic_attempt_events",
                columns: new[] { "AttemptId", "ProcessedAt", "Sequence" });

            migrationBuilder.CreateIndex(
                name: "IX_synthetic_attempt_events_AttemptId_Sequence",
                schema: "privacypipe",
                table: "synthetic_attempt_events",
                columns: new[] { "AttemptId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_synthetic_attempt_events_EvidenceId",
                schema: "privacypipe",
                table: "synthetic_attempt_events",
                column: "EvidenceId");

            migrationBuilder.CreateIndex(
                name: "IX_synthetic_attempt_plans_AttemptId_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "synthetic_attempt_plans",
                columns: new[] { "AttemptId", "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_synthetic_attempt_plans_PayloadId",
                schema: "privacypipe",
                table: "synthetic_attempt_plans",
                column: "PayloadId");

            migrationBuilder.CreateIndex(
                name: "IX_synthetic_attempt_plans_SiteId",
                schema: "privacypipe",
                table: "synthetic_attempt_plans",
                column: "SiteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "synthetic_attempt_events",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "synthetic_attempt_plans",
                schema: "privacypipe");
        }
    }
}
