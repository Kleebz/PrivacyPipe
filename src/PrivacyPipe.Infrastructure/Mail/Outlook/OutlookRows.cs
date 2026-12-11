using PrivacyPipe.Application.Mail;

namespace PrivacyPipe.Infrastructure.Mail.Outlook;

internal sealed class OutlookMailboxRow
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public Guid ClientId { get; init; }
    public Guid FixtureAccountId { get; init; }
    public OutlookAccountKind Kind { get; init; }
    public MailboxState State { get; set; }
    public byte[]? ProtectedCredentials { get; set; }
    public byte[]? ProtectedCursor { get; set; }
    public byte[]? ProtectedPendingCursor { get; set; }
    public int CursorRevision { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public OutlookDelegatedConfiguration Configuration() => new(ClientId, FixtureAccountId, Kind);
    public MailboxStatus Status() => new(new(Id), State, CursorRevision);
}

internal sealed class OutlookSubmissionRow
{
    public Guid ActionId { get; init; }
    public Guid MailboxId { get; init; }
    public MailSubmissionStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public byte[]? ProtectedReceipt { get; set; }
    public string? ReceiptMessageKey { get; set; }
}
