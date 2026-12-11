using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Cases;

public enum AttachmentStatus { Attached, AlreadyAttached, Ineligible, NotFound }
public sealed record AttachmentResult(AttachmentStatus Status, CaseId? Case = null, AttemptId? Attempt = null);
public sealed record AttemptEvent(AttemptState State, EvidenceId? Evidence);
public sealed record AttemptView(AttemptId Id, int Generation, AttemptState State, IReadOnlyList<AttemptEvent> History,
    int ObservationCount);
public sealed record CaseView(CaseId Id, BrokerOrganizationId Organization, DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt, IReadOnlyList<AttemptView> Attempts);

/// <summary>Owner-scoped local lifecycle. No dispatch capability.</summary>
public interface ICaseLifecycle
{
    Task<AttachmentResult> AttachAsync(OperatorId owner, ProfileId profile, BrokerSiteId site,
        Guid observation, CancellationToken ct);
    Task<AttemptState?> AdvanceAsync(OperatorId owner, ProfileId profile, AttemptId attempt, int expectedRevision,
        AttemptStatus status, AttemptOutcome outcome, EvidenceId? evidence, CancellationToken ct);
    Task<AttemptState?> VerifyAsync(OperatorId owner, ProfileId profile, AttemptId attempt, int expectedRevision,
        VerificationStatus verification, EvidenceId evidence, CancellationToken ct);
    Task<CaseView?> FindAsync(OperatorId owner, ProfileId profile, BrokerOrganizationId organization, CancellationToken ct);
}
