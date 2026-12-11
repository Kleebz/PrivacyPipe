using PrivacyPipe.Application.Policy;
using PrivacyPipe.Domain.Brokers;

namespace PrivacyPipe.Infrastructure.Policy;

internal sealed class PolicyPauseRow
{
    public string Target { get; init; } = "";
    public bool Paused { get; set; }
}

internal sealed class AttemptControlRow
{
    public Guid AttemptId { get; init; }
    public bool Paused { get; set; }
    public bool Stopped { get; set; }
    public bool InquiryApproved { get; set; }
    public bool DisclosureApproved { get; set; }
    public Guid ApprovalProfileVersion { get; set; }
    public DateTimeOffset? AcknowledgedDeadline { get; set; }

    public AttemptContactControls Controls() => new(Paused, Stopped, InquiryApproved, DisclosureApproved, AcknowledgedDeadline);
}

internal sealed class PolicyDecisionRow
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public Guid AttemptId { get; init; }
    public string? OrganizationId { get; init; }
    public string SiteId { get; init; } = "";
    public BrokerChannelKind Channel { get; init; }
    public ContactPurpose Purpose { get; init; }
    public PolicyReason Reason { get; init; }
    public DateTimeOffset EvaluatedAt { get; init; }
    public bool SensitiveDisclosure { get; init; }
    public bool DryRun { get; init; }
    public bool Reserved { get; init; }

    public PolicyDecision Decision() => new(Id, Reason, EvaluatedAt);
}
