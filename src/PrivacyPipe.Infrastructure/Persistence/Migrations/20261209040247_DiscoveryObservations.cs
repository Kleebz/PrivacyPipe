using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DiscoveryObservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "discovery_observations",
                schema: "privacypipe",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ObservationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    Outcome = table.Column<int>(type: "integer", nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SourceAsOf = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ProtectedEvidence = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_discovery_observations", x => new { x.OwnerId, x.ProfileId, x.SiteId, x.ObservationId, x.ProfileVersion });
                    table.CheckConstraint("ck_discovery_dates", " \"SourceAsOf\" IS NULL OR \"SourceAsOf\" <= \"ObservedAt\" ");
                    table.CheckConstraint("ck_discovery_evidence", " octet_length(\"ProtectedEvidence\") > 0 ");
                    table.CheckConstraint("ck_discovery_match", " \"Outcome\" IN (1, 2) ");
                    table.ForeignKey(
                        name: "FK_discovery_observations_broker_sites_SiteId",
                        column: x => x.SiteId,
                        principalSchema: "privacypipe",
                        principalTable: "broker_sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_discovery_observations_profiles_OwnerId_ProfileId",
                        columns: x => new { x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "profiles",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "discovery_runs",
                schema: "privacypipe",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Failure = table.Column<int>(type: "integer", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    HighCount = table.Column<int>(type: "integer", nullable: false),
                    AmbiguousCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_discovery_runs", x => new { x.OwnerId, x.ProfileId, x.SiteId, x.RequestId });
                    table.ForeignKey(
                        name: "FK_discovery_runs_broker_sites_SiteId",
                        column: x => x.SiteId,
                        principalSchema: "privacypipe",
                        principalTable: "broker_sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_discovery_runs_profiles_OwnerId_ProfileId",
                        columns: x => new { x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "profiles",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_discovery_observations_SiteId",
                schema: "privacypipe",
                table: "discovery_observations",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_discovery_runs_SiteId",
                schema: "privacypipe",
                table: "discovery_runs",
                column: "SiteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "discovery_observations",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "discovery_runs",
                schema: "privacypipe");
        }
    }
}
