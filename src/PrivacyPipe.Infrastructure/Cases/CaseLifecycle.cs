using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Cases;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Monitoring;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;

namespace PrivacyPipe.Infrastructure.Cases;

public sealed class CaseLifecycle(PrivacyPipeDbContext context, TimeProvider clock) : ICaseLifecycle
{
    public async Task<AttachmentResult> AttachAsync(OperatorId owner, ProfileId profile, BrokerSiteId site,
        Guid observation, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await new LocalPolicyJournal(context, clock, new()).LockGlobalAsync(ct);
        var authorized = await LockProfileAsync(owner, profile, ProfileScope.Discovery | ProfileScope.Removal, ct);
        if (authorized is null)
        {
            return new(AttachmentStatus.NotFound);
        }

        var result = await AttachLockedAsync(authorized, site, observation, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    // The caller holds the current profile lock and owns the transaction.
    internal async Task<AttachmentResult> AttachLockedAsync(ProfileRow authorized, BrokerSiteId site, Guid observation, CancellationToken ct)
    {
        if (context.Database.CurrentTransaction is null || !authorized.Metadata().Allows(ProfileScope.Discovery | ProfileScope.Removal))
            throw new InvalidOperationException("Authorized scoped attachment transaction required.");
        var owner = new OperatorId(authorized.OwnerId);
        var profile = new ProfileId(authorized.Id);
        var finding = await context.Set<DiscoveryObservationRow>().AsNoTracking().SingleOrDefaultAsync(row =>
            row.OwnerId == owner.Value && row.ProfileId == profile.Value && row.SiteId == site.Value &&
            row.ObservationId == observation && row.ProfileVersion == authorized.Version, ct);
        if (finding is null)
        {
            return new(AttachmentStatus.NotFound);
        }

        var prior = await context.Set<CaseObservationRow>().AsNoTracking().SingleOrDefaultAsync(row =>
            row.OwnerId == owner.Value && row.ProfileId == profile.Value && row.SiteId == site.Value &&
            row.ObservationId == observation && row.ProfileVersion == authorized.Version, ct);
        if (prior is not null)
        {
            var previous = await context.Set<AttemptRow>().AsNoTracking().SingleAsync(row => row.Id == prior.AttemptId, ct);
            return new(AttachmentStatus.AlreadyAttached, new(previous.CaseId), new(previous.Id));
        }

        string organization = await context.Set<BrokerSiteRow>().Where(row => row.Id == site.Value)
            .Select(row => row.OrganizationId).SingleAsync(ct);
        var removalCase = await context.Set<CaseRow>().SingleOrDefaultAsync(row =>
            row.OwnerId == owner.Value && row.ProfileId == profile.Value && row.OrganizationId == organization, ct);
        if (removalCase is not null)
        {
            await context.Entry(removalCase).ReloadAsync(ct);
        }

        var latest = removalCase is null ? null : await context.Set<AttemptRow>().AsNoTracking()
            .Where(row => row.CaseId == removalCase.Id).OrderByDescending(row => row.Generation).FirstAsync(ct);
        DateTimeOffset now = clock.GetUtcNow();
        bool fresh = finding.Outcome == MatchOutcome.High && finding.SourceAsOf is { } source &&
            source <= finding.ObservedAt && finding.ObservedAt <= now &&
            now - source <= IdentityMatcher.MaximumEvidenceAge;
        if (latest is null || latest.Status == AttemptStatus.Closed)
        {
            if (!fresh || (latest is not null && (latest.Outcome is not (AttemptOutcome.Removed or AttemptOutcome.Suppressed or AttemptOutcome.NoRecord) ||
                latest.Verification != VerificationStatus.ObservedAbsent ||
                latest.VerifiedAt is null || finding.SourceAsOf <= latest.VerifiedAt || finding.ObservedAt <= latest.ClosedAt)))
            {
                return new(AttachmentStatus.Ineligible);
            }

            Guid? priorAbsence = null;
            var priorAttempt = latest;
            if (priorAttempt is not null)
            {
                // Both the earlier absence and the fresh finding must describe the current profile.
                if (priorAttempt.VerificationProfileVersion != authorized.Version ||
                    await context.Set<PolicyPauseRow>().AnyAsync(row => (row.Target == "" || row.Target == organization) && row.Paused, ct) ||
                    await (from priorRow in context.Set<AttemptRow>()
                           join controls in context.Set<AttemptControlRow>() on priorRow.Id equals controls.AttemptId
                           where priorRow.CaseId == priorAttempt.CaseId && (controls.Stopped || controls.Paused)
                           select controls.AttemptId).AnyAsync(ct) ||
                    !await context.Set<CaseObservationRow>().AnyAsync(row => row.AttemptId == priorAttempt.Id &&
                        row.ProfileVersion == authorized.Version, ct))
                    return new(AttachmentStatus.Ineligible);

                priorAbsence = await (from history in context.Set<AttemptHistoryRow>()
                                      join evidence in context.Set<EvidenceRow>() on history.EvidenceId equals (Guid?)evidence.Id
                                      where history.AttemptId == priorAttempt.Id && history.Revision == priorAttempt.Revision &&
                                          history.Verification == VerificationStatus.ObservedAbsent && history.VerifiedAt == priorAttempt.VerifiedAt &&
                                          evidence.OwnerId == owner.Value && evidence.ProfileId == profile.Value &&
                                          evidence.Category == EvidenceCategory.Verification
                                      select (Guid?)evidence.Id).SingleOrDefaultAsync(ct);
                if (priorAbsence is null) return new(AttachmentStatus.Ineligible);
            }

            if (removalCase is null)
            {
                removalCase = new CaseRow
                {
                    Id = Guid.NewGuid(),
                    OwnerId = owner.Value,
                    ProfileId = profile.Value,
                    OrganizationId = organization,
                    FirstSeenAt = finding.ObservedAt,
                    LastSeenAt = finding.ObservedAt
                };
                context.Add(removalCase);
            }

            latest = new AttemptRow
            {
                Id = Guid.NewGuid(),
                CaseId = removalCase.Id,
                OwnerId = owner.Value,
                ProfileId = profile.Value,
                Generation = checked((latest?.Generation ?? 0) + 1)
            };
            latest.Apply(AttemptState.Create(now));
            context.Add(latest);
            AppendHistory(context, latest, null);
            if (priorAttempt is not null)
            {
                context.Add(new RecurrenceRow
                {
                    AttemptId = latest.Id,
                    PriorAttemptId = priorAttempt.Id,
                    CaseId = removalCase.Id,
                    OwnerId = owner.Value,
                    ProfileId = profile.Value,
                    ProfileVersion = authorized.Version,
                    SiteId = site.Value,
                    ObservationId = finding.ObservationId,
                    PriorAbsenceId = priorAbsence!.Value,
                    VerifiedAt = priorAttempt.VerifiedAt!.Value,
                    SourceAsOf = finding.SourceAsOf!.Value,
                    ObservedAt = finding.ObservedAt,
                });
            }
        }

        if (fresh && finding.ObservedAt > removalCase!.LastSeenAt)
        {
            removalCase.LastSeenAt = finding.ObservedAt;
        }

        context.Add(new CaseObservationRow
        {
            OwnerId = owner.Value,
            ProfileId = profile.Value,
            SiteId = site.Value,
            ObservationId = observation,
            ProfileVersion = authorized.Version,
            AttemptId = latest.Id
        });
        await context.SaveChangesAsync(ct);
        return new(AttachmentStatus.Attached, new(latest.CaseId), new(latest.Id));
    }

    public Task<AttemptState?> AdvanceAsync(OperatorId owner, ProfileId profile, AttemptId attempt, int expectedRevision,
        AttemptStatus status, AttemptOutcome outcome, EvidenceId? evidence, CancellationToken ct) =>
        ChangeAsync(owner, profile, attempt, expectedRevision, evidence, EvidenceCategory.Correspondence,
            (state, now) => state.Advance(status, outcome, evidence, now), ct);

    public Task<AttemptState?> VerifyAsync(OperatorId owner, ProfileId profile, AttemptId attempt, int expectedRevision,
        VerificationStatus verification, EvidenceId evidence, CancellationToken ct) =>
        ChangeAsync(owner, profile, attempt, expectedRevision, evidence, EvidenceCategory.Verification,
            (state, now) => state.Verify(verification, evidence, now), ct);

    private async Task<AttemptState?> ChangeAsync(OperatorId owner, ProfileId profile, AttemptId attempt,
        int expectedRevision, EvidenceId? evidence, EvidenceCategory category,
        Func<AttemptState, DateTimeOffset, AttemptState> change, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var authorized = await LockProfileAsync(owner, profile, ProfileScope.Removal, ct);
        if (authorized is null)
        {
            return null;
        }

        var row = await context.Set<AttemptRow>().SingleOrDefaultAsync(row =>
            row.Id == attempt.Value && row.OwnerId == owner.Value && row.ProfileId == profile.Value, ct);
        if (row is null)
        {
            return null;
        }

        await context.Entry(row).ReloadAsync(ct);
        if (row.Revision != expectedRevision)
        {
            throw new InvalidOperationException("Attempt revision conflict.");
        }

        if (evidence is { } id && !await context.Set<EvidenceRow>().AnyAsync(row =>
            row.Id == id.Value && row.OwnerId == owner.Value && row.ProfileId == profile.Value && row.Category == category, ct))
        {
            throw new InvalidOperationException("Evidence unavailable for this operation.");
        }

        var state = change(row.State(), clock.GetUtcNow());
        row.Apply(state);
        if (category == EvidenceCategory.Verification) row.VerificationProfileVersion = authorized.Version;
        AppendHistory(context, row, evidence);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return state;
    }

    public async Task<CaseView?> FindAsync(OperatorId owner, ProfileId profile, BrokerOrganizationId organization, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var removalCase = await context.Set<CaseRow>().AsNoTracking().SingleOrDefaultAsync(row =>
            row.OwnerId == owner.Value && row.ProfileId == profile.Value && row.OrganizationId == organization.Value, ct);
        if (removalCase is null)
        {
            return null;
        }

        var rows = await context.Set<AttemptRow>().AsNoTracking().Where(row => row.CaseId == removalCase.Id)
            .OrderBy(row => row.Generation).ToListAsync(ct);
        List<AttemptView> attempts = [];
        foreach (var row in rows)
        {
            var events = await context.Set<AttemptHistoryRow>().AsNoTracking().Where(history => history.AttemptId == row.Id)
                .OrderBy(history => history.Revision).ToListAsync(ct);
            int count = await context.Set<CaseObservationRow>().CountAsync(attachment => attachment.AttemptId == row.Id, ct);
            attempts.Add(new(new(row.Id), row.Generation, row.State(),
                events.Select(history => new AttemptEvent(history.State(), history.EvidenceId is { } id ? new EvidenceId(id) : null)).ToArray(), count));
        }

        return new(new(removalCase.Id), organization, removalCase.FirstSeenAt, removalCase.LastSeenAt, attempts.ToArray());
    }

    private async Task<ProfileRow?> LockProfileAsync(OperatorId owner, ProfileId profile, ProfileScope scope, CancellationToken ct)
    {
        var row = await context.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles WHERE "OwnerId" = {owner.Value} AND "Id" = {profile.Value}
            AND "RevokedAt" IS NULL FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        return row is not null && (row.Scope & scope) == scope ? row : null;
    }

    internal static void AppendHistory(PrivacyPipeDbContext context, AttemptRow row, EvidenceId? evidence) =>
        context.Add(new AttemptHistoryRow
        {
            AttemptId = row.Id,
            Revision = row.Revision,
            Status = row.Status,
            Outcome = row.Outcome,
            Verification = row.Verification,
            CreatedAt = row.CreatedAt,
            UpdatedAt = row.UpdatedAt,
            ClosedAt = row.ClosedAt,
            VerifiedAt = row.VerifiedAt,
            EvidenceId = evidence?.Value
        });
}
