using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VerifiedRecurrence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "VerificationProfileVersion",
                schema: "privacypipe",
                table: "attempts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_evidence_references_Id_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "evidence_references",
                columns: new[] { "Id", "OwnerId", "ProfileId" });

            migrationBuilder.CreateTable(
                name: "recurrence_incidents",
                schema: "privacypipe",
                columns: table => new
                {
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    PriorAttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<string>(type: "character varying(64)", nullable: false),
                    ObservationId = table.Column<Guid>(type: "uuid", nullable: false),
                    PriorAbsenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SourceAsOf = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recurrence_incidents", x => x.AttemptId);
                    table.CheckConstraint("ck_recurrence_order", " \"VerifiedAt\" < \"SourceAsOf\" AND \"SourceAsOf\" <= \"ObservedAt\" AND \"PriorAttemptId\" <> \"AttemptId\" ");
                    table.ForeignKey(
                        name: "FK_recurrence_incidents_attempts_AttemptId_OwnerId_ProfileId",
                        columns: x => new { x.AttemptId, x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "attempts",
                        principalColumns: new[] { "Id", "OwnerId", "ProfileId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_recurrence_incidents_attempts_PriorAttemptId_OwnerId_Profil~",
                        columns: x => new { x.PriorAttemptId, x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "attempts",
                        principalColumns: new[] { "Id", "OwnerId", "ProfileId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_recurrence_incidents_cases_CaseId_OwnerId_ProfileId",
                        columns: x => new { x.CaseId, x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "cases",
                        principalColumns: new[] { "Id", "OwnerId", "ProfileId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_recurrence_incidents_discovery_observations_OwnerId_Profile~",
                        columns: x => new { x.OwnerId, x.ProfileId, x.SiteId, x.ObservationId, x.ProfileVersion },
                        principalSchema: "privacypipe",
                        principalTable: "discovery_observations",
                        principalColumns: new[] { "OwnerId", "ProfileId", "SiteId", "ObservationId", "ProfileVersion" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_recurrence_incidents_evidence_references_PriorAbsenceId_Own~",
                        columns: x => new { x.PriorAbsenceId, x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "evidence_references",
                        principalColumns: new[] { "Id", "OwnerId", "ProfileId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_recurrence_incidents_AttemptId_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "recurrence_incidents",
                columns: new[] { "AttemptId", "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_recurrence_incidents_CaseId",
                schema: "privacypipe",
                table: "recurrence_incidents",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_recurrence_incidents_CaseId_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "recurrence_incidents",
                columns: new[] { "CaseId", "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_recurrence_incidents_OwnerId_ProfileId_SiteId_ObservationId~",
                schema: "privacypipe",
                table: "recurrence_incidents",
                columns: new[] { "OwnerId", "ProfileId", "SiteId", "ObservationId", "ProfileVersion" });

            migrationBuilder.CreateIndex(
                name: "IX_recurrence_incidents_PriorAbsenceId_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "recurrence_incidents",
                columns: new[] { "PriorAbsenceId", "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_recurrence_incidents_PriorAttemptId",
                schema: "privacypipe",
                table: "recurrence_incidents",
                column: "PriorAttemptId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_recurrence_incidents_PriorAttemptId_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "recurrence_incidents",
                columns: new[] { "PriorAttemptId", "OwnerId", "ProfileId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recurrence_incidents",
                schema: "privacypipe");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_evidence_references_Id_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "evidence_references");

            migrationBuilder.DropColumn(
                name: "VerificationProfileVersion",
                schema: "privacypipe",
                table: "attempts");
        }
    }
}
