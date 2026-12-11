using System.ComponentModel;
using ModelContextProtocol.Server;
using PrivacyPipe.Cli;

namespace PrivacyPipe.Mcp;

[McpServerToolType]
public sealed class ReadTools
{
    [McpServerTool(Name = "status", ReadOnly = true, UseStructuredContent = true), Description("Read local dry-run and worker capability status.")]
    public static Task<ClientResult> Status(LocalApiClient client, CancellationToken ct) => client.McpStatusAsync(ct);

    [McpServerTool(Name = "case_history", ReadOnly = true, UseStructuredContent = true), Description("Read redacted history for an opaque case ID in the configured profile scope.")]
    public static Task<ClientResult> CaseHistory(LocalApiClient client, Guid caseId, CancellationToken ct) =>
        caseId == Guid.Empty ? Task.FromResult(LocalApiClient.Error(2, "invalid_case")) : client.McpHistoryAsync(caseId, ct);

    [McpServerTool(Name = "pending", ReadOnly = true, UseStructuredContent = true), Description("Read bounded pending review summaries for the configured profile.")]
    public static Task<ClientResult> Pending(LocalApiClient client, CancellationToken ct) => client.McpPendingAsync(ct);
}
