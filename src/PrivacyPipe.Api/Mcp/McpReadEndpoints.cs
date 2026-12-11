using PrivacyPipe.Api.Auth;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Dashboard;
using PrivacyPipe.Infrastructure.Recovery;
using PrivacyPipe.Infrastructure.Review;

namespace PrivacyPipe.Api.Mcp;

internal static class McpReadEndpoints
{
    internal static void MapMcpReadEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/mcp").RequireAuthorization("McpReadOnly");
        group.MapGet("/status", async (LocalOpsStatusService ops, CancellationToken ct) => await ops.ReadAsync(ct));
        group.MapGet("/cases/{id:guid}", async (Guid id, LocalCredentials credentials, DashboardReadService dashboard, CancellationToken ct) =>
            credentials.McpProfile is { } scope &&
            await dashboard.HistoryAsync(new OperatorId(credentials.OperatorId), id, ct, scope) is { } history
                ? Results.Ok(history) : Results.NotFound());
        group.MapGet("/pending", async (LocalCredentials credentials, PendingActionStore store, CancellationToken ct) =>
            credentials.McpProfile is { } scope
                ? Results.Ok(await store.ListAsync(new OperatorId(credentials.OperatorId), 0, 100, ct, scope))
                : Results.Forbid());
    }
}
