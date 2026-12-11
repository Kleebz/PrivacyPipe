using PrivacyPipe.Domain.Cases;

namespace PrivacyPipe.Infrastructure.Cases;

internal sealed class CaseRow
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public string OrganizationId { get; init; } = "";
    public DateTimeOffset FirstSeenAt { get; init; }
    public DateTimeOffset LastSeenAt { get; set; }
}

internal sealed class AttemptRow
{
    public Guid Id { get; init; }
    public Guid CaseId { get; init; }
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public int Generation { get; init; }
    public AttemptStatus Status { get; set; }
    public AttemptOutcome Outcome { get; set; }
    public VerificationStatus Verification { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public Guid? VerificationProfileVersion { get; set; }
    public int Revision { get; set; }

    public AttemptState State() => new(Status, Outcome, Verification, CreatedAt, UpdatedAt, ClosedAt, VerifiedAt, Revision);

    public void Apply(AttemptState state)
    {
        Status = state.Status;
        Outcome = state.Outcome;
        Verification = state.Verification;
        CreatedAt = state.CreatedAt;
        UpdatedAt = state.UpdatedAt;
        ClosedAt = state.ClosedAt;
        VerifiedAt = state.VerifiedAt;
        Revision = state.Revision;
    }
}

internal sealed class AttemptHistoryRow
{
    public Guid AttemptId { get; init; }
    public int Revision { get; init; }
    public AttemptStatus Status { get; init; }
    public AttemptOutcome Outcome { get; init; }
    public VerificationStatus Verification { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public DateTimeOffset? ClosedAt { get; init; }
    public DateTimeOffset? VerifiedAt { get; init; }
    public Guid? EvidenceId { get; init; }

    public AttemptState State() => new(Status, Outcome, Verification, CreatedAt, UpdatedAt, ClosedAt, VerifiedAt, Revision);
}

internal sealed class CaseObservationRow
{
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public string SiteId { get; init; } = "";
    public Guid ObservationId { get; init; }
    public Guid ProfileVersion { get; init; }
    public Guid AttemptId { get; init; }
}
