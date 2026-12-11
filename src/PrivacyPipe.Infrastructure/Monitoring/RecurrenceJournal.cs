using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Monitoring;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;

namespace PrivacyPipe.Infrastructure.Monitoring;

internal sealed class RecurrenceRow
{
    public Guid AttemptId { get; init; }
    public Guid PriorAttemptId { get; init; }
    public Guid CaseId { get; init; }
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public Guid ProfileVersion { get; init; }
    public string SiteId { get; init; } = "";
    public Guid ObservationId { get; init; }
    public Guid PriorAbsenceId { get; init; }
    public DateTimeOffset VerifiedAt { get; init; }
    public DateTimeOffset SourceAsOf { get; init; }
    public DateTimeOffset ObservedAt { get; init; }

    internal RecurrenceIncident Incident() => new(new(AttemptId), new(PriorAttemptId), new(SiteId),
        ObservationId, ProfileVersion, new(PriorAbsenceId), VerifiedAt, SourceAsOf, ObservedAt);
}

public sealed class RecurrenceJournal(PrivacyPipeDbContext context, RecurrenceThresholds? thresholds = null)
{
    public async Task<RecurrenceReview?> FindAsync(OperatorId owner, ProfileId profile, BrokerOrganizationId organization, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var removalCase = await context.Set<CaseRow>().AsNoTracking().SingleOrDefaultAsync(row =>
            row.OwnerId == owner.Value && row.ProfileId == profile.Value && row.OrganizationId == organization.Value &&
            context.Set<ProfileRow>().Any(p => p.OwnerId == owner.Value && p.Id == profile.Value &&
                p.RevokedAt == null && (p.Scope & ProfileScope.Removal) != 0), ct);
        if (removalCase is null) return null;
        var incidents = await context.Set<RecurrenceRow>().AsNoTracking().Where(row => row.CaseId == removalCase.Id &&
            row.OwnerId == owner.Value && row.ProfileId == profile.Value).OrderBy(row => row.ObservedAt).ThenBy(row => row.AttemptId).ToListAsync(ct);
        return new(new(removalCase.Id), organization, incidents.Count, (thresholds ?? new()).Flag(incidents.Count),
            incidents.Select(row => row.Incident()).ToArray());
    }
}
