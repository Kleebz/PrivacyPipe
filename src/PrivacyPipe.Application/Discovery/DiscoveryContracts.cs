using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Discovery;

public enum DiscoveryRunStatus
{
    Findings = 1,
    Ambiguous = 2,
    NoMatchingCandidate = 3,
    NoRecord = 4,
    Unsupported = 5,
    Inaccessible = 6,
    RetryableFailure = 7,
    PermanentFailure = 8,
    TimedOut = 9,
    ProfileDenied = 10,
    ProfileChanged = 11,
    DryRunBlocked = 12,
    UnknownSite = 13,
    ObservationConflict = 14,
}

public sealed record DiscoveryWorkItem(Guid RequestId, BrokerSiteId SiteId);

public sealed record DiscoveryRunSummary(Guid RequestId, ProfileId ProfileId, BrokerSiteId SiteId,
    DiscoveryRunStatus Status, AdapterFailure Failure, DateTimeOffset CompletedAt, int HighCount, int AmbiguousCount);

/// <summary>Only minimized, structured derived evidence; never includes raw observed identity fields.</summary>
public sealed record DiscoveryFinding(Guid ObservationId, DateTimeOffset ObservedAt, DateTimeOffset? SourceAsOf,
    MatchOutcome Outcome, IReadOnlyList<MatchReason> Reasons);

public interface IDiscoveryRepository
{
    Task<DiscoveryRunSummary?> FindRunAsync(OperatorId owner, ProfileId profileId, BrokerSiteId siteId,
        Guid requestId, Guid profileVersion, CancellationToken ct);

    Task<DiscoveryRunSummary> SaveAsync(ProfileMetadata profile, DiscoveryRunSummary result,
        IReadOnlyList<DiscoveryFinding> findings, CancellationToken ct);
}
