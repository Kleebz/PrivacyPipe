using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LocalActionIntents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "action_intents",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Slot = table.Column<int>(type: "integer", nullable: false),
                    SiteId = table.Column<string>(type: "character varying(64)", nullable: false),
                    Channel = table.Column<int>(type: "integer", nullable: false),
                    Purpose = table.Column<int>(type: "integer", nullable: false),
                    SensitiveDisclosure = table.Column<bool>(type: "boolean", nullable: false),
                    SyntheticFaultExercise = table.Column<bool>(type: "boolean", nullable: false),
                    PayloadId = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyDecisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReservationId = table.Column<Guid>(type: "uuid", nullable: true),
                    State = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_action_intents", x => x.Id);
                    table.CheckConstraint("ck_intent_reservation", " \"State\" IN (1, 4) OR \"ReservationId\" IS NOT NULL ");
                    table.CheckConstraint("ck_intent_slot", " (\"Purpose\" IN (1, 2) AND \"Slot\" = 0) OR (\"Purpose\" = 3 AND \"Slot\" IN (1, 2)) ");
                    table.CheckConstraint("ck_intent_state", " \"State\" BETWEEN 1 AND 8 AND \"Revision\" > 0 AND (\"State\" < 5 OR \"SyntheticFaultExercise\") ");
                    table.ForeignKey(
                        name: "FK_action_intents_attempts_AttemptId_OwnerId_ProfileId",
                        columns: x => new { x.AttemptId, x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "attempts",
                        principalColumns: new[] { "Id", "OwnerId", "ProfileId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_action_intents_broker_sites_SiteId",
                        column: x => x.SiteId,
                        principalSchema: "privacypipe",
                        principalTable: "broker_sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_action_intents_evidence_references_PayloadId",
                        column: x => x.PayloadId,
                        principalSchema: "privacypipe",
                        principalTable: "evidence_references",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_action_intents_policy_decisions_PolicyDecisionId",
                        column: x => x.PolicyDecisionId,
                        principalSchema: "privacypipe",
                        principalTable: "policy_decisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_action_intents_policy_decisions_ReservationId",
                        column: x => x.ReservationId,
                        principalSchema: "privacypipe",
                        principalTable: "policy_decisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "intent_events",
                schema: "privacypipe",
                columns: table => new
                {
                    IntentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PolicyDecisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_intent_events", x => new { x.IntentId, x.Revision });
                    table.ForeignKey(
                        name: "FK_intent_events_action_intents_IntentId",
                        column: x => x.IntentId,
                        principalSchema: "privacypipe",
                        principalTable: "action_intents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_intent_events_evidence_references_EvidenceId",
                        column: x => x.EvidenceId,
                        principalSchema: "privacypipe",
                        principalTable: "evidence_references",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_intent_events_policy_decisions_PolicyDecisionId",
                        column: x => x.PolicyDecisionId,
                        principalSchema: "privacypipe",
                        principalTable: "policy_decisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_action_intents_AttemptId_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "action_intents",
                columns: new[] { "AttemptId", "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_action_intents_AttemptId_Slot",
                schema: "privacypipe",
                table: "action_intents",
                columns: new[] { "AttemptId", "Slot" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_action_intents_PayloadId",
                schema: "privacypipe",
                table: "action_intents",
                column: "PayloadId");

            migrationBuilder.CreateIndex(
                name: "IX_action_intents_PolicyDecisionId",
                schema: "privacypipe",
                table: "action_intents",
                column: "PolicyDecisionId");

            migrationBuilder.CreateIndex(
                name: "IX_action_intents_ReservationId",
                schema: "privacypipe",
                table: "action_intents",
                column: "ReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_action_intents_SiteId",
                schema: "privacypipe",
                table: "action_intents",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_intent_events_EvidenceId",
                schema: "privacypipe",
                table: "intent_events",
                column: "EvidenceId");

            migrationBuilder.CreateIndex(
                name: "IX_intent_events_PolicyDecisionId",
                schema: "privacypipe",
                table: "intent_events",
                column: "PolicyDecisionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "intent_events",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "action_intents",
                schema: "privacypipe");
        }
    }
}
