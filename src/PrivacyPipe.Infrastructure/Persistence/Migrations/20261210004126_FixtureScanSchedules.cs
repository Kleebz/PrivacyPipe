using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FixtureScanSchedules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_discovery_runs_OwnerId_ProfileId_SiteId_RequestId_ProfileVe~",
                schema: "privacypipe",
                table: "discovery_runs",
                columns: new[] { "OwnerId", "ProfileId", "SiteId", "RequestId", "ProfileVersion" });

            migrationBuilder.CreateTable(
                name: "discovery_run_observations",
                schema: "privacypipe",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<string>(type: "character varying(64)", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    ObservationId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_discovery_run_observations", x => new { x.OwnerId, x.ProfileId, x.SiteId, x.RequestId, x.ProfileVersion, x.ObservationId });
                    table.ForeignKey(
                        name: "FK_discovery_run_observations_discovery_observations_OwnerId_P~",
                        columns: x => new { x.OwnerId, x.ProfileId, x.SiteId, x.ObservationId, x.ProfileVersion },
                        principalSchema: "privacypipe",
                        principalTable: "discovery_observations",
                        principalColumns: new[] { "OwnerId", "ProfileId", "SiteId", "ObservationId", "ProfileVersion" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_discovery_run_observations_discovery_runs_OwnerId_ProfileId~",
                        columns: x => new { x.OwnerId, x.ProfileId, x.SiteId, x.RequestId, x.ProfileVersion },
                        principalSchema: "privacypipe",
                        principalTable: "discovery_runs",
                        principalColumns: new[] { "OwnerId", "ProfileId", "SiteId", "RequestId", "ProfileVersion" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fixture_scan_schedules",
                schema: "privacypipe",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<string>(type: "character varying(64)", nullable: false),
                    ProfileVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    NextDueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Cadence = table.Column<int>(type: "integer", nullable: false),
                    MinimumScanDays = table.Column<int>(type: "integer", nullable: false),
                    AbsenceStreak = table.Column<int>(type: "integer", nullable: false),
                    Paused = table.Column<bool>(type: "boolean", nullable: false),
                    PendingRequest = table.Column<Guid>(type: "uuid", nullable: true),
                    ClaimedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastRequest = table.Column<Guid>(type: "uuid", nullable: true),
                    LastOutcome = table.Column<int>(type: "integer", nullable: true),
                    LastCompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fixture_scan_schedules", x => new { x.OwnerId, x.ProfileId, x.SiteId });
                    table.CheckConstraint("ck_scan_cadence", " \"Cadence\" BETWEEN 1 AND 5 AND \"MinimumScanDays\" BETWEEN 1 AND 365 AND \"AbsenceStreak\" BETWEEN 0 AND 3 ");
                    table.CheckConstraint("ck_scan_request", " (\"PendingRequest\" IS NULL) = (\"ClaimedAt\" IS NULL) AND (\"LastRequest\" IS NULL) = (\"LastCompletedAt\" IS NULL) AND (\"LastRequest\" IS NULL) = (\"LastOutcome\" IS NULL) ");
                    table.ForeignKey(
                        name: "FK_fixture_scan_schedules_broker_sites_SiteId",
                        column: x => x.SiteId,
                        principalSchema: "privacypipe",
                        principalTable: "broker_sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fixture_scan_schedules_profiles_OwnerId_ProfileId",
                        columns: x => new { x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "profiles",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_discovery_run_observations_OwnerId_ProfileId_SiteId_Observa~",
                schema: "privacypipe",
                table: "discovery_run_observations",
                columns: new[] { "OwnerId", "ProfileId", "SiteId", "ObservationId", "ProfileVersion" });

            migrationBuilder.CreateIndex(
                name: "IX_fixture_scan_schedules_NextDueAt",
                schema: "privacypipe",
                table: "fixture_scan_schedules",
                column: "NextDueAt");

            migrationBuilder.CreateIndex(
                name: "IX_fixture_scan_schedules_SiteId",
                schema: "privacypipe",
                table: "fixture_scan_schedules",
                column: "SiteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "discovery_run_observations",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "fixture_scan_schedules",
                schema: "privacypipe");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_discovery_runs_OwnerId_ProfileId_SiteId_RequestId_ProfileVe~",
                schema: "privacypipe",
                table: "discovery_runs");
        }
    }
}
