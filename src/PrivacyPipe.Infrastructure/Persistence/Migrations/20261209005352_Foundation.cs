using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Foundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The initial empty schema is provisioned by the database administrator.
            // This migration establishes EF's migration history without domain tables.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No domain objects to remove.
        }
    }
}
