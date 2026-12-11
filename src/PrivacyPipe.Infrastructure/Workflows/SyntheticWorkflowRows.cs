using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Brokers;

namespace PrivacyPipe.Infrastructure.Workflows;

internal sealed class SyntheticPlanRow
{
    public Guid AttemptId { get; init; }
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public Guid ProfileVersion { get; init; }
    public string SiteId { get; init; } = "";
    public BrokerChannelKind Channel { get; init; }
    public Guid PayloadId { get; init; }
    public bool SimulateUncertainty { get; init; }
    public DateTimeOffset? DueAt { get; set; }
}

internal sealed class SyntheticEventRow
{
    public Guid Id { get; init; }
    public Guid AttemptId { get; init; }
    public int Sequence { get; init; }
    public SyntheticEventKind Kind { get; init; }
    public Guid? EvidenceId { get; init; }
    public DateTimeOffset QueuedAt { get; init; }
    public DateTimeOffset? ProcessedAt { get; set; }
}
