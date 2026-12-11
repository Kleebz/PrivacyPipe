using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Infrastructure.Discovery;

internal sealed class DiscoveryRunRow
{
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public string SiteId { get; init; } = "";
    public Guid RequestId { get; init; }
    public Guid ProfileVersion { get; init; }
    public DiscoveryRunStatus Status { get; init; }
    public AdapterFailure Failure { get; init; }
    public DateTimeOffset CompletedAt { get; init; }
    public int HighCount { get; init; }
    public int AmbiguousCount { get; init; }

    internal DiscoveryRunSummary Summary() => new(RequestId, new ProfileId(ProfileId), new BrokerSiteId(SiteId),
        Status, Failure, CompletedAt, HighCount, AmbiguousCount);
}

internal sealed class DiscoveryObservationRow
{
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public string SiteId { get; init; } = "";
    public Guid ObservationId { get; init; }
    public Guid ProfileVersion { get; init; }
    public MatchOutcome Outcome { get; init; }
    public DateTimeOffset ObservedAt { get; init; }
    public DateTimeOffset? SourceAsOf { get; init; }
    public byte[] ProtectedEvidence { get; init; } = [];
}

internal sealed class DiscoveryRunObservationRow
{
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public string SiteId { get; init; } = "";
    public Guid RequestId { get; init; }
    public Guid ProfileVersion { get; init; }
    public Guid ObservationId { get; init; }
}
