using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FixtureBrowserTasks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fixture_browser_tasks",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Scenario = table.Column<int>(type: "integer", nullable: false),
                    SessionReference = table.Column<Guid>(type: "uuid", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    CredentialDigest = table.Column<byte[]>(type: "bytea", nullable: true),
                    LeaseUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewedAlternative = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fixture_browser_tasks", x => x.Id);
                    table.CheckConstraint("ck_browser_task_kind", " \"Scenario\" BETWEEN 1 AND 4 AND \"State\" BETWEEN 1 AND 7 ");
                    table.CheckConstraint("ck_browser_task_lease", " (\"CredentialDigest\" IS NULL) = (\"LeaseUntil\" IS NULL) AND (\"LeaseUntil\" IS NULL OR \"LeaseUntil\" <= \"ExpiresAt\") AND (\"CredentialDigest\" IS NULL OR octet_length(\"CredentialDigest\") = 32) AND (\"State\" <> 2 OR \"CredentialDigest\" IS NOT NULL) ");
                    table.ForeignKey(
                        name: "FK_fixture_browser_tasks_attempts_AttemptId_OwnerId_ProfileId",
                        columns: x => new { x.AttemptId, x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "attempts",
                        principalColumns: new[] { "Id", "OwnerId", "ProfileId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fixture_browser_tasks_synthetic_attempt_plans_AttemptId",
                        column: x => x.AttemptId,
                        principalSchema: "privacypipe",
                        principalTable: "synthetic_attempt_plans",
                        principalColumn: "AttemptId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fixture_browser_tasks_AttemptId_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "fixture_browser_tasks",
                columns: new[] { "AttemptId", "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_fixture_browser_tasks_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "fixture_browser_tasks",
                columns: new[] { "OwnerId", "ProfileId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "fixture_browser_tasks",
                schema: "privacypipe");
        }
    }
}
