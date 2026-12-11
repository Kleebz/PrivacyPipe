using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;

namespace PrivacyPipe.Application.Monitoring;

public enum RecurrenceFlag { None, IncreasedMonitoring, Repeated, EscalationReview }

public sealed record RecurrenceThresholds
{
    public RecurrenceThresholds(int repeatAt = 2, int escalationAt = 3)
    {
        if (repeatAt < 2 || escalationAt <= repeatAt)
            throw new ArgumentException("Recurrence thresholds must be strictly increasing.");
        RepeatAt = repeatAt;
        EscalationAt = escalationAt;
    }

    public int RepeatAt { get; }
    public int EscalationAt { get; }

    public RecurrenceFlag Flag(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return count >= EscalationAt ? RecurrenceFlag.EscalationReview :
            count >= RepeatAt ? RecurrenceFlag.Repeated :
            count > 0 ? RecurrenceFlag.IncreasedMonitoring : RecurrenceFlag.None;
    }
}

/// <summary>Evidence pointers for human review, not a finding of wrongdoing or permission to contact.</summary>
public sealed record RecurrenceIncident(AttemptId Attempt, AttemptId PriorAttempt, BrokerSiteId Site,
    Guid Observation, Guid ProfileVersion, EvidenceId PriorAbsence, DateTimeOffset VerifiedAt,
    DateTimeOffset SourceAsOf, DateTimeOffset ObservedAt);

public sealed record RecurrenceReview(CaseId Case, BrokerOrganizationId Organization, int Count,
    RecurrenceFlag Flag, IReadOnlyList<RecurrenceIncident> Incidents);
