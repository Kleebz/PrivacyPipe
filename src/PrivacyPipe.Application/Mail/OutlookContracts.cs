using PrivacyPipe.Application.Outbox;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Mail;

public readonly record struct MailboxId(Guid Value);
public enum OutlookAccountKind { Personal = 1, Organization }
public enum MailboxState { MissingCredentials = 1, Ready, ReauthorizationRequired, RefreshFailed, Revoked }
public sealed record MailboxStatus(MailboxId Id, MailboxState State, int CursorRevision);

/// <summary>Only the synthetic authority accepts this configuration; no browser sign-in or network client.</summary>
public sealed record OutlookDelegatedConfiguration
{
    public OutlookDelegatedConfiguration(Guid clientId, Guid dedicatedFixtureAccount, OutlookAccountKind kind)
    {
        if (clientId == Guid.Empty || dedicatedFixtureAccount == Guid.Empty || !Enum.IsDefined(kind))
            throw new ArgumentException("Invalid dedicated fixture mailbox configuration.");
        ClientId = clientId;
        DedicatedFixtureAccount = dedicatedFixtureAccount;
        Kind = kind;
    }

    public Guid ClientId { get; }
    public Guid DedicatedFixtureAccount { get; }
    public OutlookAccountKind Kind { get; }
    public static IReadOnlyList<string> ConsentScopes { get; } =
        Array.AsReadOnly(new[] { "openid", "profile", "offline_access", "Mail.Read", "Mail.Send" });
    public override string ToString() => "OutlookDelegatedConfiguration [redacted]";
}

public enum FixtureOAuthStatus { Success = 1, InteractionRequired, InvalidGrant, Revoked, TemporarilyUnavailable, InvalidResult }

public sealed record FixtureTokenCache(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt)
{
    public override string ToString() => "FixtureTokenCache [redacted]";
}

public sealed record FixtureOAuthResult(FixtureOAuthStatus Status, Guid VerifiedFixtureAccount = default,
    IReadOnlyList<string>? GrantedMailScopes = null, FixtureTokenCache? Cache = null)
{
    public override string ToString() => $"FixtureOAuthResult {Status} [redacted]";
}

/// <summary>
/// Mock of supported delegated auth library operations (interactive acquisition with PKCE and silent acquisition).
/// Verified account means the fixture authority verified identity; it is not an unvalidated token claim.
/// </summary>
public interface IOutlookFixtureAuthority
{
    Task<FixtureOAuthResult> AcquireInteractiveFixtureAsync(OutlookDelegatedConfiguration configuration, CancellationToken ct);
    Task<FixtureOAuthResult> AcquireSilentFixtureAsync(OutlookDelegatedConfiguration configuration, string refreshToken, CancellationToken ct);
}

public enum FixtureGraphOperation { SubmitSynthetic = 1, ReadInboxDelta, LookupSentSynthetic }

/// <summary>Closed operation list, no arbitrary URL transport or real network implementation.</summary>
public sealed record FixtureGraphRequest(FixtureGraphOperation Operation, string FixtureAccessToken,
    FixtureMailRequest? Mail = null, MailCursor? Cursor = null, ActionIntentId? Action = null)
{
    public override string ToString() => $"FixtureGraphRequest {Operation} [redacted]";
}

public sealed record FixtureGraphResponse(int StatusCode, string? Body = null, TimeSpan? RetryAfter = null)
{
    public override string ToString() => $"FixtureGraphResponse {StatusCode} [redacted]";
}

public interface IOutlookFixtureTransport
{
    Task<FixtureGraphResponse> ExchangeFixtureAsync(FixtureGraphRequest request, CancellationToken ct);
}

/// <summary>Untrusted provider data. Fixture-only; never put this in workflow history or logs.</summary>
public sealed record OutlookFixtureReply(ProviderMessageId Message, ProviderThreadId Thread, string InternetMessageId,
    string? InReplyTo, MailCorrelationId? Correlation, string Sender, DateTimeOffset ReceivedAt, string PlainText,
    bool HasAttachments, bool PlainBody)
{
    public override string ToString() => "OutlookFixtureReply [redacted]";
}

public sealed class OutlookFixturePage
{
    public OutlookFixturePage(MailboxId mailbox, int revision, MailCursor next, bool hasMore,
        IReadOnlyList<OutlookFixtureReply> messages)
    {
        Mailbox = mailbox;
        CursorRevision = revision;
        NextCursor = next;
        HasMore = hasMore;
        Messages = Array.AsReadOnly(messages.ToArray());
    }

    public MailboxId Mailbox { get; }
    public int CursorRevision { get; }
    public MailCursor NextCursor { get; }
    public bool HasMore { get; }
    public IReadOnlyList<OutlookFixtureReply> Messages { get; }
    public override string ToString() => "OutlookFixturePage [redacted]";
}

public sealed record OutlookReadResult(MailReadStatus Status, OutlookFixturePage? Page = null);
public sealed record OutlookSentFixtureReceipt(MailReceipt Receipt, string InternetMessageId, string Recipient)
{
    public override string ToString() => "OutlookSentFixtureReceipt [redacted]";
}
