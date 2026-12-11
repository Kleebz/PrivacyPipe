using PrivacyPipe.Application.Browser;
using PrivacyPipe.Domain.Brokers;

namespace PrivacyPipe.Infrastructure.Browser;

internal sealed class BrowserTaskRow
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public Guid ProfileVersion { get; init; }
    public Guid AttemptId { get; init; }
    public BrowserFixtureScenario Scenario { get; init; }
    public Guid SessionReference { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public BrowserTaskState State { get; set; }
    public DateTimeOffset? LastOutcomeAt { get; set; }
    public byte[]? CredentialDigest { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public BrokerChannelKind? ReviewedAlternative { get; set; }

    public BrowserTaskView View(DateTimeOffset now) => new(Id, new(ProfileId), new(AttemptId),
        ExpiresAt <= now && State is BrowserTaskState.Queued or BrowserTaskState.Running or BrowserTaskState.Retryable
            ? BrowserTaskState.Expired : State, SessionReference, ExpiresAt, ReviewedAlternative);
}
