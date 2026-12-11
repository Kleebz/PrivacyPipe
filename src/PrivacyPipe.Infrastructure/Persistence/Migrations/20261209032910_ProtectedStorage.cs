using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProtectedStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_profiles_OwnerId_Id",
                schema: "privacypipe",
                table: "profiles");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_profiles_OwnerId_Id",
                schema: "privacypipe",
                table: "profiles",
                columns: new[] { "OwnerId", "Id" });

            migrationBuilder.CreateTable(
                name: "evidence_references",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProtectedPayload = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evidence_references", x => x.Id);
                    table.CheckConstraint("ck_evidence_category", " \"Category\" IN (1, 2, 3) ");
                    table.CheckConstraint("ck_evidence_payload", " octet_length(\"ProtectedPayload\") > 0 ");
                    table.ForeignKey(
                        name: "FK_evidence_references_profiles_OwnerId_ProfileId",
                        columns: x => new { x.OwnerId, x.ProfileId },
                        principalSchema: "privacypipe",
                        principalTable: "profiles",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "protected_access_audit",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OperatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ObjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Operation = table.Column<int>(type: "integer", nullable: false),
                    Outcome = table.Column<int>(type: "integer", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_protected_access_audit", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_evidence_references_OwnerId_ProfileId",
                schema: "privacypipe",
                table: "evidence_references",
                columns: new[] { "OwnerId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_protected_access_audit_ProfileId_OccurredAt",
                schema: "privacypipe",
                table: "protected_access_audit",
                columns: new[] { "ProfileId", "OccurredAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "evidence_references",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "protected_access_audit",
                schema: "privacypipe");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_profiles_OwnerId_Id",
                schema: "privacypipe",
                table: "profiles");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_OwnerId_Id",
                schema: "privacypipe",
                table: "profiles",
                columns: new[] { "OwnerId", "Id" });
        }
    }
}
