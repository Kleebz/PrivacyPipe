using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IdentityProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "privacypipe");

            migrationBuilder.CreateTable(
                name: "profiles",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Scope = table.Column<int>(type: "integer", nullable: false),
                    AuthorizedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false),
                    ProtectedPayload = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles", x => x.Id);
                    table.CheckConstraint("ck_profiles_dates", " \"UpdatedAt\" >= \"AuthorizedAt\" AND (\"RevokedAt\" IS NULL OR (\"RevokedAt\" >= \"AuthorizedAt\" AND \"RevokedAt\" <= \"UpdatedAt\")) ");
                    table.CheckConstraint("ck_profiles_ids", " \"Id\" <> '00000000-0000-0000-0000-000000000000' AND \"OwnerId\" <> '00000000-0000-0000-0000-000000000000' AND \"Version\" <> '00000000-0000-0000-0000-000000000000' ");
                    table.CheckConstraint("ck_profiles_kind", " \"Kind\" IN (1, 2) ");
                    table.CheckConstraint("ck_profiles_payload", " octet_length(\"ProtectedPayload\") > 0 ");
                    table.CheckConstraint("ck_profiles_scope", " \"Scope\" > 0 AND (\"Scope\" & 7) = \"Scope\" ");
                });

            migrationBuilder.CreateIndex(
                name: "IX_profiles_OwnerId_Id",
                schema: "privacypipe",
                table: "profiles",
                columns: new[] { "OwnerId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "profiles",
                schema: "privacypipe");
        }
    }
}
