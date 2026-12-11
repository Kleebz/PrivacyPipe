using PrivacyPipe.Application.Policy;
using PrivacyPipe.Domain.Evidence;

namespace PrivacyPipe.Application.Outbox;

public readonly record struct ActionIntentId(Guid Value);

public enum IntentState
{
    Pending = 1, Reserved, DryRunCompleted, Blocked, SyntheticInProgress,
    DeliveryUnknown, SyntheticConfirmed, SyntheticNotSent,
}

public sealed record IntentRequest(PolicyRequest Policy, int Slot, EvidenceId Payload, bool SyntheticFaultExercise = false);
public sealed record IntentEvent(int Revision, IntentState State, DateTimeOffset OccurredAt, Guid PolicyDecisionId, EvidenceId? Evidence);
public sealed record IntentView(ActionIntentId Id, int Slot, IntentState State, int Revision,
    IReadOnlyList<IntentEvent> History);
public sealed record IntentResult(ActionIntentId? Id, PolicyReason Reason);
