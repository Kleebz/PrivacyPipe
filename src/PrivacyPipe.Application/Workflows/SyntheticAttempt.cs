using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Workflows;

public enum SyntheticEventKind
{
    NoRecord = 1, Removed, Suppressed, Refused, PendingAction, ActionResolved,
    Cancel, DeliveryConfirmed, DeliveryNotSent,
}

public sealed record SyntheticAttemptPlan(OperatorId Owner, ProfileId Profile, AttemptId Attempt,
    BrokerSiteId Site, BrokerChannelKind Channel, EvidenceId Payload, bool SimulateUncertainty = false);

public sealed record SyntheticAttemptEvent(Guid Id, SyntheticEventKind Kind, EvidenceId? Evidence = null);

// This is the only business progress shape serialized into Temporal history.
public sealed record SyntheticProgress(AttemptStatus Status, AttemptOutcome Outcome, DateTimeOffset? DueAt)
{
    public bool Finished => Status == AttemptStatus.Closed;
}

public interface ISyntheticAttemptStore
{
    Task<SyntheticProgress> TickAsync(AttemptId attempt, CancellationToken ct);
    Task<SyntheticProgress> CancelAsync(AttemptId attempt, CancellationToken ct);
}
