using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Mail;
using PrivacyPipe.Application.Outbox;

namespace PrivacyPipe.Infrastructure.Tests;

internal sealed class OutlookFixtureTestTransport(WorkflowFixture.Clock clock) : IOutlookFixtureAuthority, IOutlookFixtureTransport
{
    internal FixtureOAuthStatus InteractiveStatus { get; set; } = FixtureOAuthStatus.Success;
    internal FixtureOAuthStatus RefreshStatus { get; set; } = FixtureOAuthStatus.Success;
    internal bool WrongAccount { get; set; }
    internal int InteractiveCalls { get; private set; }
    internal int RefreshCalls { get; private set; }
    internal int TransportCalls { get; private set; }
    internal List<FixtureGraphOperation> Operations { get; } = [];
    internal Queue<FixtureGraphResponse> Responses { get; } = new();
    internal MailCursor? LastCursor { get; private set; }
    internal string? LastAccess { get; private set; }

    public Task<FixtureOAuthResult> AcquireInteractiveFixtureAsync(OutlookDelegatedConfiguration configuration, CancellationToken ct)
    {
        InteractiveCalls++;
        return Task.FromResult(TokenResult(configuration, InteractiveStatus, 0));
    }

    public Task<FixtureOAuthResult> AcquireSilentFixtureAsync(OutlookDelegatedConfiguration configuration, string refreshToken, CancellationToken ct)
    {
        RefreshCalls++;
        Assert.IsTrue(refreshToken.StartsWith("fixture-refresh-", StringComparison.Ordinal));
        return Task.FromResult(TokenResult(configuration, RefreshStatus, RefreshCalls));
    }

    private FixtureOAuthResult TokenResult(OutlookDelegatedConfiguration config, FixtureOAuthStatus status, int generation) =>
        status != FixtureOAuthStatus.Success ? new(status) : new(status,
            WrongAccount ? Guid.NewGuid() : config.DedicatedFixtureAccount,
            ["Mail.Read", "Mail.Send"], new($"fixture-access-{generation}", $"fixture-refresh-{generation}", clock.Now.AddHours(1)));

    public Task<FixtureGraphResponse> ExchangeFixtureAsync(FixtureGraphRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Assert.IsTrue(request.FixtureAccessToken.StartsWith("fixture-access-", StringComparison.Ordinal));
        TransportCalls++;
        Operations.Add(request.Operation);
        LastCursor = request.Cursor;
        LastAccess = request.FixtureAccessToken;
        return Task.FromResult(Responses.Dequeue());
    }

    internal static string Cursor(string token) => "https://graph.microsoft.com/v1.0/me/mailFolders/inbox/messages/delta?$deltatoken=" + token;

    internal static string Page(string cursor, params object[] replies) =>
        JsonSerializer.Serialize(new Dictionary<string, object> { ["value"] = replies, ["@odata.deltaLink"] = cursor });

    internal static object Reply(ActionIntentId action, string sender, string text, string id = "fixture-reply",
        string thread = "fixture-thread", string parent = "<fixture-sent@broker.invalid>", bool attachment = false, bool plain = true,
        DateTimeOffset? received = null, bool includeCorrelation = true) => new
        {
            id,
            conversationId = thread,
            internetMessageId = $"<{id}@broker.invalid>",
            from = new { emailAddress = new { address = sender } },
            receivedDateTime = received ?? new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero),
            body = new { contentType = plain ? "text" : "html", content = text },
            hasAttachments = attachment,
            internetMessageHeaders = includeCorrelation ?
                new[] { new { name = "In-Reply-To", value = parent }, new { name = "X-PrivacyPipe-Correlation", value = action.Value.ToString("N") } } :
                new[] { new { name = "In-Reply-To", value = parent } },
        };

    internal static string Receipt(ActionIntentId action, string recipient) => JsonSerializer.Serialize(new
    {
        value = new[] { new
        {
            id = "fixture-sent", conversationId = "fixture-thread", internetMessageId = "<fixture-sent@broker.invalid>",
            toRecipients = new[] { new { emailAddress = new { address = recipient } } },
            internetMessageHeaders = new[] { new { name = "X-PrivacyPipe-Correlation", value = action.Value.ToString("N") } },
        } },
    });
}
