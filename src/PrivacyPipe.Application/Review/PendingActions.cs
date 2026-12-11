using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Review;

public enum PendingActionKind { ResponseReview = 1, IdentityVerification, AccessRestriction, Paperwork, SensitiveDocument, AgentAnalysisReview }
public enum PendingActionStatus { Pending = 1, Approved, Rejected, Expired, Consumed }
public enum ReviewDecision { Approve = 1, Reject }
public enum ReviewResolutionStatus { Recorded = 1, NotFound, Conflict, Expired, BindingMismatch }

/// <summary>Safe list/notification shape: only opaque IDs, types and times.</summary>
public sealed record PendingActionNotice(Guid Id, ProfileId Profile, AttemptId Attempt, PendingActionKind Kind,
    PendingActionStatus Status, DateTimeOffset ExpiresAt, int Revision);

public sealed record PendingActionDetail(PendingActionNotice Notice, OperatorId AssignedTo, DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt, EvidenceId? Evidence, BrokerSiteId Site, BrokerChannelKind Channel, string Destination);

public sealed record PendingActionRequest(Guid Id, PendingActionKind Kind, EvidenceId? Evidence, DateTimeOffset ExpiresAt);
public sealed record PendingActionResolution(int Revision, ReviewDecision Decision, EvidenceId? ApprovedEvidence = null,
    string? ApprovedDestination = null);
public sealed record ReviewResolution(ReviewResolutionStatus Status, AttemptId? WakeAttempt = null);
