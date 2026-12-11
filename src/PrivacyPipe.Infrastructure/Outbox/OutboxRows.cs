using PrivacyPipe.Application.Outbox;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Infrastructure.Outbox;

internal sealed class ActionIntentRow
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public Guid AttemptId { get; init; }
    public int Slot { get; init; }
    public string SiteId { get; init; } = "";
    public BrokerChannelKind Channel { get; init; }
    public ContactPurpose Purpose { get; init; }
    public bool SensitiveDisclosure { get; init; }
    public bool SyntheticFaultExercise { get; init; }
    public Guid PayloadId { get; init; }
    public Guid PolicyDecisionId { get; set; }
    public Guid? ReservationId { get; set; }
    public IntentState State { get; set; }
    public int Revision { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public PolicyRequest Policy() => new(new OperatorId(OwnerId), new ProfileId(ProfileId), new AttemptId(AttemptId),
        new BrokerSiteId(SiteId), Channel, Purpose, SensitiveDisclosure);
}

internal sealed class IntentEventRow
{
    public Guid IntentId { get; init; }
    public int Revision { get; init; }
    public IntentState State { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public Guid PolicyDecisionId { get; init; }
    public Guid? EvidenceId { get; init; }
}
