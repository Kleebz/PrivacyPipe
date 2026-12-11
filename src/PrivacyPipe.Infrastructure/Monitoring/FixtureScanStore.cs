using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Cases;
using PrivacyPipe.Application.Monitoring;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;

namespace PrivacyPipe.Infrastructure.Monitoring;

/// <summary>Explicit local fixture schedule and durable claims. No background poller, source fetch or inquiry.</summary>
public sealed class FixtureScanStore(PrivacyPipeDbContext context, TimeProvider clock, RecurrenceThresholds? thresholds = null)
{
    private const ProfileScope ReadScope = ProfileScope.Discovery | ProfileScope.Monitoring;

    public async Task<ScanScheduleView?> RegisterAsync(OperatorId owner, ProfileId profile, BrokerSiteId site,
        int minimumScanDays, CancellationToken ct)
    {
        if (minimumScanDays is < 1 or > 365) throw new ArgumentOutOfRangeException(nameof(minimumScanDays));
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var authorized = await LockProfileAsync(owner, profile, ct);
        var reviewed = await ReadSiteAsync(site, ct);
        if (authorized is null || reviewed is null) return null;
        minimumScanDays = Math.Max(minimumScanDays, reviewed.Policy.MinimumWaitDays);
        var row = await LoadAsync(owner, profile, site, ct);
        var now = clock.GetUtcNow();
        if (row is null)
        {
            row = new()
            {
                OwnerId = owner.Value,
                ProfileId = profile.Value,
                SiteId = site.Value,
                ProfileVersion = authorized.Version,
                NextDueAt = now,
                Cadence = ScanCadence.Regular,
                MinimumScanDays = minimumScanDays
            };
            context.Add(row);
        }
        else
        {
            if (row.MinimumScanDays != minimumScanDays)
                throw new InvalidOperationException("Review the existing fixture cadence before changing its minimum.");
            if (row.ProfileVersion != authorized.Version)
            {
                row.ProfileVersion = authorized.Version;
                row.PendingRequest = null;
                row.ClaimedAt = null;
                row.AbsenceStreak = 0;
                row.NextDueAt = Later(now, row.LastCompletedAt?.AddDays(row.MinimumScanDays) ?? now);
                row.Cadence = ScanCadence.Regular;
            }
        }
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return row.View();
    }

    public async Task<IReadOnlyList<ScanScheduleView>> ListAsync(OperatorId owner, CancellationToken ct)
    {
        var rows = await context.Set<ScanScheduleRow>().AsNoTracking().Where(item => item.OwnerId == owner.Value &&
            context.Set<ProfileRow>().Any(p => p.OwnerId == owner.Value && p.Id == item.ProfileId &&
                p.RevokedAt == null && p.Version == item.ProfileVersion && (p.Scope & ReadScope) == ReadScope))
            .OrderBy(item => item.NextDueAt).ThenBy(item => item.ProfileId).ThenBy(item => item.SiteId).Take(100).ToListAsync(ct);
        return rows.Select(row => row.View()).ToArray();
    }

    public async Task<ScanScheduleView?> FindAsync(OperatorId owner, ProfileId profile, BrokerSiteId site, CancellationToken ct)
    {
        var row = await context.Set<ScanScheduleRow>().AsNoTracking().SingleOrDefaultAsync(item =>
            item.OwnerId == owner.Value && item.ProfileId == profile.Value && item.SiteId == site.Value &&
            context.Set<ProfileRow>().Any(p => p.OwnerId == owner.Value && p.Id == profile.Value &&
                p.RevokedAt == null && p.Version == item.ProfileVersion && (p.Scope & ReadScope) == ReadScope), ct);
        return row?.View();
    }

    public async Task<bool> SetPausedAsync(OperatorId owner, ProfileId profile, BrokerSiteId site, bool paused, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var authorized = await LockProfileAsync(owner, profile, ct);
        var row = await LoadAsync(owner, profile, site, ct);
        if (authorized is null || row is null || row.ProfileVersion != authorized.Version) return false;
        row.Paused = paused;
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<ScanClaim> ClaimDueAsync(OperatorId owner, ProfileId profile, BrokerSiteId site, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var global = await new LocalPolicyJournal(context, clock, new()).LockGlobalAsync(ct);
        var authorized = await LockProfileAsync(owner, profile, ct);
        var reviewed = await ReadSiteAsync(site, ct);
        var row = await LoadAsync(owner, profile, site, ct);
        if (authorized is null || reviewed is null || row is null || row.ProfileVersion != authorized.Version)
            return new(ScanClaimStatus.Denied);
        if (global.Paused || row.Paused || await OrganizationPausedAsync(reviewed, ct)) return new(ScanClaimStatus.Paused, row.View());
        if (row.PendingRequest is not null) return new(ScanClaimStatus.AlreadyPending, row.View());
        var latest = await LatestAttemptAsync(owner, profile, reviewed, ct);
        // The first verification scan after a fictional removal/suppression uses the closure anchor.
        if (latest is { Status: AttemptStatus.Closed, Outcome: AttemptOutcome.Removed or AttemptOutcome.Suppressed, ClosedAt: { } closed } &&
            latest.Verification == VerificationStatus.NotChecked && (row.LastCompletedAt is null || row.LastCompletedAt <= closed))
        {
            var due = MonitoringPolicy.After(closed, row.MinimumScanDays, 0, 0, true, latest.Id);
            row.NextDueAt = Later(due.At, row.LastCompletedAt?.AddDays(row.MinimumScanDays) ?? due.At);
            row.Cadence = due.Cadence;
        }
        if (row.NextDueAt > clock.GetUtcNow())
        {
            await context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(ScanClaimStatus.NotDue, row.View());
        }
        row.PendingRequest = Guid.NewGuid();
        row.ClaimedAt = clock.GetUtcNow();
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(ScanClaimStatus.Claimed, row.View());
    }

    public async Task<ScanCompletion> CompleteAsync(OperatorId owner, ProfileId profile, BrokerSiteId site, Guid request, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        try
        {
            var global = await new LocalPolicyJournal(context, clock, new()).LockGlobalAsync(ct);
            var authorized = await LockProfileAsync(owner, profile, ct);
            var reviewed = await ReadSiteAsync(site, ct);
            var row = await LoadAsync(owner, profile, site, ct);
            if (authorized is null || reviewed is null || row is null || row.ProfileVersion != authorized.Version || request == Guid.Empty)
                return new(ScanCompletionStatus.Denied);
            if (row.LastRequest == request) return new(ScanCompletionStatus.AlreadyCompleted, row.View());
            if (row.PendingRequest != request) return new(ScanCompletionStatus.Denied);
            if (global.Paused || row.Paused || await OrganizationPausedAsync(reviewed, ct))
                return new(ScanCompletionStatus.Paused, row.View());

            var run = await context.Set<DiscoveryRunRow>().AsNoTracking().SingleOrDefaultAsync(result =>
                result.OwnerId == owner.Value && result.ProfileId == profile.Value && result.SiteId == site.Value &&
                result.RequestId == request && result.ProfileVersion == row.ProfileVersion, ct);
            if (run is null || run.CompletedAt < row.ClaimedAt || run.CompletedAt > clock.GetUtcNow())
                return new(ScanCompletionStatus.MissingRun, row.View());

            var observations = await (from link in context.Set<DiscoveryRunObservationRow>().AsNoTracking()
                                      join finding in context.Set<DiscoveryObservationRow>().AsNoTracking()
                                          on new { link.OwnerId, link.ProfileId, link.SiteId, link.ObservationId, link.ProfileVersion }
                                          equals new { finding.OwnerId, finding.ProfileId, finding.SiteId, finding.ObservationId, finding.ProfileVersion }
                                      where link.OwnerId == owner.Value && link.ProfileId == profile.Value && link.SiteId == site.Value &&
                                          link.RequestId == request && link.ProfileVersion == row.ProfileVersion
                                      orderby finding.Outcome, finding.ObservationId
                                      select link.ObservationId).ToListAsync(ct);
            if (observations.Count != run.HighCount + run.AmbiguousCount)
                return new(ScanCompletionStatus.MissingRun, row.View());

            int attached = 0;
            if (authorized.Metadata().Allows(ProfileScope.Removal))
            {
                var lifecycle = new CaseLifecycle(context, clock);
                foreach (var observation in observations)
                {
                    var result = await lifecycle.AttachLockedAsync(authorized, site, observation, ct);
                    if (result.Status == AttachmentStatus.Attached) attached++;
                }
            }
            var latest = await LatestAttemptAsync(owner, profile, reviewed, ct);
            row.AbsenceStreak = MonitoringPolicy.NextAbsenceStreak(row.AbsenceStreak, run.Status);
            int recurrences = latest is null ? 0 : await context.Set<RecurrenceRow>().CountAsync(incident =>
                incident.CaseId == latest.CaseId && incident.OwnerId == owner.Value && incident.ProfileId == profile.Value, ct);
            var due = MonitoringPolicy.After(run.CompletedAt, row.MinimumScanDays, row.AbsenceStreak,
                recurrences, false, request, thresholds);
            row.NextDueAt = due.At;
            row.Cadence = due.Cadence;
            row.LastRequest = request;
            row.LastOutcome = run.Status;
            row.LastCompletedAt = run.CompletedAt;
            row.PendingRequest = null;
            row.ClaimedAt = null;
            await context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(ScanCompletionStatus.Completed, row.View(), attached);
        }
        catch
        {
            context.ChangeTracker.Clear();
            throw;
        }
    }

    private async Task<ProfileRow?> LockProfileAsync(OperatorId owner, ProfileId profile, CancellationToken ct)
    {
        var row = await context.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles WHERE "OwnerId"={owner.Value} AND "Id"={profile.Value} AND "RevokedAt" IS NULL FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        return row?.Metadata().Allows(ReadScope) == true ? row : null;
    }

    private async Task<BrokerSite?> ReadSiteAsync(BrokerSiteId id, CancellationToken ct)
    {
        var site = await new BrokerRegistryRepository(context).FindSiteAsync(id, ct);
        return site is not null && site.RelationshipEvidence.Kind == RegistrySourceKind.FictionalFixture &&
            site.Policy.Reviewed && (site.Capabilities & BrokerCapability.ReadOnlyDiscovery) != 0 &&
            site.Channels.Count(channel => channel.Enabled && channel.Kind == BrokerChannelKind.ReadOnlyDiscovery &&
                channel.Evidence?.Kind == RegistrySourceKind.FictionalFixture) == 1 ? site : null;
    }

    private async Task<ScanScheduleRow?> LoadAsync(OperatorId owner, ProfileId profile, BrokerSiteId site, CancellationToken ct)
    {
        var row = await context.Set<ScanScheduleRow>().SingleOrDefaultAsync(item =>
            item.OwnerId == owner.Value && item.ProfileId == profile.Value && item.SiteId == site.Value, ct);
        if (row is not null) await context.Entry(row).ReloadAsync(ct);
        return row;
    }

    private Task<bool> OrganizationPausedAsync(BrokerSite site, CancellationToken ct) =>
        context.Set<PolicyPauseRow>().AnyAsync(row => row.Target == site.OrganizationId.Value && row.Paused, ct);

    private Task<AttemptRow?> LatestAttemptAsync(OperatorId owner, ProfileId profile, BrokerSite site, CancellationToken ct) =>
        (from attempt in context.Set<AttemptRow>().AsNoTracking()
         join removalCase in context.Set<CaseRow>().AsNoTracking() on attempt.CaseId equals removalCase.Id
         where removalCase.OwnerId == owner.Value && removalCase.ProfileId == profile.Value && removalCase.OrganizationId == site.OrganizationId.Value
         orderby attempt.Generation descending
         select attempt).FirstOrDefaultAsync(ct);

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
}
