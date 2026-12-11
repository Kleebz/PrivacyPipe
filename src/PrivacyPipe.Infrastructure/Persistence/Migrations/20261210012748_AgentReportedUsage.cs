using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivacyPipe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgentReportedUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CachedInputTokens",
                schema: "privacypipe",
                table: "agent_usage",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InputTokens",
                schema: "privacypipe",
                table: "agent_usage",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OutputTokens",
                schema: "privacypipe",
                table: "agent_usage",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReasoningOutputTokens",
                schema: "privacypipe",
                table: "agent_usage",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_agent_usage_tokens",
                schema: "privacypipe",
                table: "agent_usage",
                sql: " (\"InputTokens\" IS NULL AND \"CachedInputTokens\" IS NULL AND \"OutputTokens\" IS NULL AND \"ReasoningOutputTokens\" IS NULL) OR (\"InputTokens\" IS NOT NULL AND \"CachedInputTokens\" IS NOT NULL AND \"OutputTokens\" IS NOT NULL AND \"ReasoningOutputTokens\" IS NOT NULL AND \"InputTokens\" BETWEEN 0 AND 100000000 AND \"OutputTokens\" BETWEEN 0 AND 100000000 AND \"CachedInputTokens\" BETWEEN 0 AND \"InputTokens\" AND \"ReasoningOutputTokens\" BETWEEN 0 AND \"OutputTokens\") ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_agent_usage_tokens",
                schema: "privacypipe",
                table: "agent_usage");

            migrationBuilder.DropColumn(
                name: "CachedInputTokens",
                schema: "privacypipe",
                table: "agent_usage");

            migrationBuilder.DropColumn(
                name: "InputTokens",
                schema: "privacypipe",
                table: "agent_usage");

            migrationBuilder.DropColumn(
                name: "OutputTokens",
                schema: "privacypipe",
                table: "agent_usage");

            migrationBuilder.DropColumn(
                name: "ReasoningOutputTokens",
                schema: "privacypipe",
                table: "agent_usage");
        }
    }
}
