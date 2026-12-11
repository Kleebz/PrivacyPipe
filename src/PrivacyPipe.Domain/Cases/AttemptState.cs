using PrivacyPipe.Domain.Evidence;

namespace PrivacyPipe.Domain.Cases;

public readonly record struct CaseId(Guid Value);
public readonly record struct AttemptId(Guid Value);

public enum AttemptStatus
{
    Created = 1, PolicyChecked, Prepared, Submitting, AwaitingResponse,
    AwaitingAction, FollowUpDue, DeliveryUnknown, Closed,
}

public enum AttemptOutcome
{
    None, Removed, Suppressed, NoRecord, Refused, Unresolved, Cancelled,
}

public enum VerificationStatus
{
    NotChecked, ObservedAbsent, ObservedPresent, Inaccessible,
}

/// <summary>Local lifecycle facts; these transitions do not authorize or execute an external action.</summary>
public sealed record AttemptState(AttemptStatus Status, AttemptOutcome Outcome, VerificationStatus Verification,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? ClosedAt, DateTimeOffset? VerifiedAt,
    int Revision)
{
    public bool CountsAsRemoval => Status == AttemptStatus.Closed && Outcome == AttemptOutcome.Removed;

    public static AttemptState Create(DateTimeOffset now) =>
        new(AttemptStatus.Created, AttemptOutcome.None, VerificationStatus.NotChecked, now, now, null, null, 1);

    public AttemptState Advance(AttemptStatus next, AttemptOutcome outcome, EvidenceId? evidence, DateTimeOffset now)
    {
        if (!Enum.IsDefined(next) || !Enum.IsDefined(outcome) || now < UpdatedAt ||
            Status == AttemptStatus.Closed || (next == AttemptStatus.Closed) != (outcome != AttemptOutcome.None))
        {
            throw new InvalidOperationException("Invalid attempt transition.");
        }

        bool hasEvidence = evidence is { IsEmpty: false };
        bool allowed = next == AttemptStatus.Closed
            ? outcome switch
            {
                AttemptOutcome.Unresolved => true,
                AttemptOutcome.Cancelled => Status != AttemptStatus.DeliveryUnknown && Status != AttemptStatus.Submitting,
                _ => hasEvidence && Status is AttemptStatus.AwaitingResponse or AttemptStatus.AwaitingAction or AttemptStatus.FollowUpDue,
            }
            : (Status, next) switch
            {
                (AttemptStatus.Created, AttemptStatus.PolicyChecked) => true,
                (AttemptStatus.PolicyChecked, AttemptStatus.Prepared) => true,
                (AttemptStatus.Prepared, AttemptStatus.Submitting) => true,
                (AttemptStatus.Submitting, AttemptStatus.AwaitingResponse) => true,
                (AttemptStatus.Submitting, AttemptStatus.DeliveryUnknown) => true,
                (AttemptStatus.DeliveryUnknown, AttemptStatus.AwaitingResponse) => hasEvidence,
                (AttemptStatus.AwaitingResponse, AttemptStatus.AwaitingAction or AttemptStatus.FollowUpDue) => true,
                (AttemptStatus.AwaitingAction, AttemptStatus.AwaitingResponse or AttemptStatus.FollowUpDue) => true,
                (AttemptStatus.FollowUpDue, AttemptStatus.AwaitingResponse) => true,
                _ => false,
            };
        if (!allowed)
        {
            throw new InvalidOperationException("Invalid attempt transition.");
        }

        return this with
        {
            Status = next,
            Outcome = outcome,
            UpdatedAt = now,
            ClosedAt = next == AttemptStatus.Closed ? now : null,
            Revision = checked(Revision + 1)
        };
    }

    public AttemptState Verify(VerificationStatus verification, EvidenceId evidence, DateTimeOffset now)
    {
        if (Status != AttemptStatus.Closed || !Enum.IsDefined(verification) ||
            verification == VerificationStatus.NotChecked || evidence.IsEmpty || now < UpdatedAt)
        {
            throw new InvalidOperationException("Invalid verification.");
        }

        return this with
        {
            Verification = verification,
            VerifiedAt = now,
            UpdatedAt = now,
            Revision = checked(Revision + 1)
        };
    }
}
