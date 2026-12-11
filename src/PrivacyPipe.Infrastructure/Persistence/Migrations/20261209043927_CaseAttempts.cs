using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CaseAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cases",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<string>(type: "character varying(64)", nullable: false),
                    FirstSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cases", x => x.Id);
                    table.UniqueConstraint("AK_cases_Id_OwnerId_ProfileId", x => new { x.Id, x.OwnerId, x.ProfileId });
                    table.CheckConstraint("ck_cases_dates", " \"LastSeenAt\" >= \"FirstSeenAt\" ");
                    table.ForeignKey(
                        name: "FK_cases_broker_organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalSchema: "privacypipe",
                        principalTable: "broker_organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cases_profiles_OwnerId_ProfileId",
                        columns: x => new { x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "profiles",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attempts",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Generation = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Outcome = table.Column<int>(type: "integer", nullable: false),
                    Verification = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attempts", x => x.Id);
                    table.UniqueConstraint("AK_attempts_Id_OwnerId_ProfileId", x => new { x.Id, x.OwnerId, x.ProfileId });
                    table.CheckConstraint("ck_attempt_dates", " \"UpdatedAt\" >= \"CreatedAt\" AND (\"ClosedAt\" IS NULL OR \"ClosedAt\" BETWEEN \"CreatedAt\" AND \"UpdatedAt\") AND (\"Verification\" = 0) = (\"VerifiedAt\" IS NULL) AND (\"VerifiedAt\" IS NULL OR (\"ClosedAt\" IS NOT NULL AND \"VerifiedAt\" BETWEEN \"ClosedAt\" AND \"UpdatedAt\")) ");
                    table.CheckConstraint("ck_attempt_sequence", " \"Generation\" > 0 AND \"Revision\" > 0 ");
                    table.CheckConstraint("ck_attempt_state", " \"Status\" BETWEEN 1 AND 9 AND \"Outcome\" BETWEEN 0 AND 6 AND \"Verification\" BETWEEN 0 AND 3 ");
                    table.CheckConstraint("ck_attempt_terminal", " (\"Status\" = 9) = (\"Outcome\" <> 0) AND (\"Status\" = 9) = (\"ClosedAt\" IS NOT NULL) ");
                    table.ForeignKey(
                        name: "FK_attempts_cases_CaseId_OwnerId_ProfileId",
                        columns: x => new { x.CaseId, x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "cases",
                        principalColumns: new[] { "Id", "OwnerId", "ProfileId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attempt_history",
                schema: "privacypipe",
                columns: table => new
                {
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Outcome = table.Column<int>(type: "integer", nullable: false),
                    Verification = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attempt_history", x => new { x.AttemptId, x.Revision });
                    table.ForeignKey(
                        name: "FK_attempt_history_attempts_AttemptId",
                        column: x => x.AttemptId,
                        principalSchema: "privacypipe",
                        principalTable: "attempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_attempt_history_evidence_references_EvidenceId",
                        column: x => x.EvidenceId,
                        principalSchema: "privacypipe",
                        principalTable: "evidence_references",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "case_observations",
                schema: "privacypipe",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<string>(type: "character varying(64)", nullable: false),
                    ObservationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_observations", x => new { x.OwnerId, x.ProfileId, x.SiteId, x.ObservationId, x.ProfileVersion });
                    table.ForeignKey(
                        name: "FK_case_observations_attempts_AttemptId_OwnerId_ProfileId",
                        columns: x => new { x.AttemptId, x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "attempts",
                        principalColumns: new[] { "Id", "OwnerId", "ProfileId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_case_observations_discovery_observations_OwnerId_ProfileId_~",
                        columns: x => new { x.OwnerId, x.ProfileId, x.SiteId, x.ObservationId, x.ProfileVersion },
                        principalSchema: "privacypipe",
                        principalTable: "discovery_observations",
                        principalColumns: new[] { "OwnerId", "ProfileId", "SiteId", "ObservationId", "ProfileVersion" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_attempt_history_EvidenceId",
                schema: "privacypipe",
                table: "attempt_history",
                column: "EvidenceId");

            migrationBuilder.CreateIndex(
                name: "IX_attempts_CaseId",
                schema: "privacypipe",
                table: "attempts",
                column: "CaseId",
                unique: true,
                filter: " \"Status\" <> 9 ");

            migrationBuilder.CreateIndex(
                name: "IX_attempts_CaseId_Generation",
                schema: "privacypipe",
                table: "attempts",
                columns: new[] { "CaseId", "Generation" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_attempts_CaseId_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "attempts",
                columns: new[] { "CaseId", "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_case_observations_AttemptId_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "case_observations",
                columns: new[] { "AttemptId", "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_cases_OrganizationId",
                schema: "privacypipe",
                table: "cases",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_cases_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "cases",
                columns: new[] { "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_cases_ProfileId_OrganizationId",
                schema: "privacypipe",
                table: "cases",
                columns: new[] { "ProfileId", "OrganizationId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "attempt_history",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "case_observations",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "attempts",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "cases",
                schema: "privacypipe");
        }
    }
}
