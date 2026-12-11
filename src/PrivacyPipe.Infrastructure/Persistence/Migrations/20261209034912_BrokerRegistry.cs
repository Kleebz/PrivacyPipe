using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BrokerRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "broker_organizations",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Document = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_broker_organizations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "broker_aliases",
                schema: "privacypipe",
                columns: table => new
                {
                    Key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    OrganizationId = table.Column<string>(type: "character varying(64)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_broker_aliases", x => x.Key);
                    table.ForeignKey(
                        name: "FK_broker_aliases_broker_organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalSchema: "privacypipe",
                        principalTable: "broker_organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "broker_sites",
                schema: "privacypipe",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OrganizationId = table.Column<string>(type: "character varying(64)", nullable: false),
                    Host = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                    Document = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_broker_sites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_broker_sites_broker_organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalSchema: "privacypipe",
                        principalTable: "broker_organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_broker_aliases_OrganizationId",
                schema: "privacypipe",
                table: "broker_aliases",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_broker_sites_Host",
                schema: "privacypipe",
                table: "broker_sites",
                column: "Host",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_broker_sites_OrganizationId",
                schema: "privacypipe",
                table: "broker_sites",
                column: "OrganizationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "broker_aliases",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "broker_sites",
                schema: "privacypipe");

            migrationBuilder.DropTable(
                name: "broker_organizations",
                schema: "privacypipe");
        }
    }
}
