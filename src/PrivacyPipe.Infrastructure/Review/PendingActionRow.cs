using PrivacyPipe.Application.Review;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Evidence;

namespace PrivacyPipe.Infrastructure.Review;

internal sealed class PendingActionRow
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public Guid ProfileVersion { get; init; }
    public Guid AttemptId { get; init; }
    public PendingActionKind Kind { get; init; }
    public Guid? EvidenceId { get; init; }
    public string SiteId { get; init; } = "";
    public BrokerChannelKind Channel { get; init; }
    public string Destination { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public ReviewDecision? Decision { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }

    internal PendingActionStatus Status(DateTimeOffset now) =>
        ConsumedAt is not null ? PendingActionStatus.Consumed :
        Decision == ReviewDecision.Reject ? PendingActionStatus.Rejected :
        ExpiresAt <= now ? PendingActionStatus.Expired :
        Decision == ReviewDecision.Approve ? PendingActionStatus.Approved : PendingActionStatus.Pending;

    internal PendingActionNotice Notice(DateTimeOffset now) =>
        new(Id, new(ProfileId), new(AttemptId), Kind, Status(now), ExpiresAt, Decision is null ? 1 : 2);

    internal PendingActionDetail Detail(DateTimeOffset now) =>
        new(Notice(now), new(OwnerId), CreatedAt, ResolvedAt,
            EvidenceId is { } id ? new EvidenceId(id) : null, new(SiteId), Channel, Destination);
}
