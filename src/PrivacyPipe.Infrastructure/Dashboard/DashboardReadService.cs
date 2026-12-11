using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Dashboard;
using PrivacyPipe.Application.Monitoring;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Monitoring;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Review;

namespace PrivacyPipe.Infrastructure.Dashboard;

/// <summary>Read-only minimized owner-scoped dashboard projections; no protected payload reads or business mutations.</summary>
public sealed class DashboardReadService(PrivacyPipeDbContext db, TimeProvider clock, RecurrenceThresholds? thresholds = null)
{
    private const int PageLimit = 100;

    public async Task<DashboardOverview> OverviewAsync(OperatorId owner, CancellationToken ct)
    {
        if (owner.IsEmpty) throw new ArgumentException("Operator required.");
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var active = db.Set<ProfileRow>().AsNoTracking().Where(p => p.OwnerId == owner.Value && p.RevokedAt == null);
        var removal = active.Where(p => (p.Scope & ProfileScope.Removal) != 0);
        var cases = db.Set<CaseRow>().AsNoTracking().Where(r => r.OwnerId == owner.Value && removal.Any(p => p.Id == r.ProfileId));
        var attempts = db.Set<AttemptRow>().AsNoTracking().Where(r => r.OwnerId == owner.Value && removal.Any(p => p.Id == r.ProfileId));
        var removed = attempts.Where(r => r.Status == AttemptStatus.Closed && r.Outcome == AttemptOutcome.Removed);
        int verified = await removed.CountAsync(r => r.Verification == VerificationStatus.ObservedAbsent &&
            removal.Any(p => p.Id == r.ProfileId && p.Version == r.VerificationProfileVersion), ct);
        var recurrence = db.Set<RecurrenceRow>().AsNoTracking().Where(r => r.OwnerId == owner.Value &&
            removal.Any(p => p.Id == r.ProfileId));
        var now = clock.GetUtcNow();
        var reviews = db.Set<PendingActionRow>().AsNoTracking().Where(r => r.OwnerId == owner.Value &&
            removal.Any(p => p.Id == r.ProfileId && p.Version == r.ProfileVersion) && r.ConsumedAt == null && r.Decision !=
                PrivacyPipe.Application.Review.ReviewDecision.Reject);
        var counts = new DashboardCounts(await active.CountAsync(ct), await cases.CountAsync(ct),
            await attempts.CountAsync(r => r.Status != AttemptStatus.Closed, ct),
            await removed.CountAsync(ct) - verified, verified,
            await attempts.CountAsync(r => r.Status == AttemptStatus.Closed && r.Outcome == AttemptOutcome.NoRecord, ct),
            await reviews.CountAsync(r => r.Decision == null && r.ExpiresAt > now, ct),
            await recurrence.Select(r => r.CaseId).Distinct().CountAsync(ct),
            await db.Set<DiscoveryRunRow>().CountAsync(r => r.OwnerId == owner.Value && active.Any(p => p.Id == r.ProfileId &&
                p.Version == r.ProfileVersion && (p.Scope & ProfileScope.Discovery) != 0), ct));

        var page = await cases.OrderByDescending(r => r.LastSeenAt).ThenBy(r => r.Id).Take(PageLimit + 1).ToListAsync(ct);
        var ids = page.Take(PageLimit).Select(r => r.Id).ToArray();
        var latest = await attempts.Where(r => ids.Contains(r.CaseId) && !attempts.Any(newer =>
            newer.CaseId == r.CaseId && newer.Generation > r.Generation)).ToListAsync(ct);
        var profileIds = page.Select(r => r.ProfileId).ToArray();
        var versions = await removal.Where(p => profileIds.Contains(p.Id)).Select(p => new { p.Id, p.Version }).ToDictionaryAsync(p => p.Id, p => p.Version, ct);
        var countsByCase = await recurrence.Where(r => ids.Contains(r.CaseId)).GroupBy(r => r.CaseId)
            .Select(g => new { CaseId = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.CaseId, g => g.Count, ct);
        var latestByCase = latest.ToDictionary(r => r.CaseId);
        var rules = thresholds ?? new();
        var views = page.Take(PageLimit).Select(r =>
        {
            int count = countsByCase.GetValueOrDefault(r.Id);
            return new DashboardCase(r.Id, r.ProfileId, r.OrganizationId, r.LastSeenAt, count, rules.Flag(count),
                latestByCase.TryGetValue(r.Id, out var last) ? View(last, versions[r.ProfileId]) : null);
        }).ToArray();
        var actions = await reviews.OrderBy(r => r.ExpiresAt).ThenBy(r => r.Id).Take(PageLimit + 1).ToListAsync(ct);
        return new(counts, views, actions.Take(PageLimit).Select(r => r.Notice(now)).ToArray(), page.Count > PageLimit, actions.Count > PageLimit);
    }

    public async Task<DashboardCaseHistory?> HistoryAsync(OperatorId owner, Guid caseId, CancellationToken ct, Guid? allowedProfile = null)
    {
        if (owner.IsEmpty || caseId == Guid.Empty) return null;
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var owned = await (from row in db.Set<CaseRow>().AsNoTracking()
                           join profile in db.Set<ProfileRow>().AsNoTracking() on row.ProfileId equals profile.Id
                           where row.Id == caseId && row.OwnerId == owner.Value && profile.OwnerId == owner.Value &&
                               (allowedProfile == null || profile.Id == allowedProfile) &&
                               profile.RevokedAt == null && (profile.Scope & ProfileScope.Removal) != 0
                           select new { row.OrganizationId, profile.Version }).SingleOrDefaultAsync(ct);
        if (owned is null) return null;
        var attempts = await db.Set<AttemptRow>().AsNoTracking().Where(r => r.CaseId == caseId && r.OwnerId == owner.Value)
            .OrderByDescending(r => r.Generation).Take(PageLimit + 1).ToListAsync(ct);
        var ids = attempts.Take(PageLimit).Select(r => r.Id).ToArray();
        var history = await db.Set<AttemptHistoryRow>().AsNoTracking().Where(r => ids.Contains(r.AttemptId))
            .OrderByDescending(r => r.UpdatedAt).ThenByDescending(r => r.Revision).Take(257).ToListAsync(ct);
        return new(caseId, owned.OrganizationId, attempts.Take(PageLimit).Select(r => View(r, owned.Version)).ToArray(),
            history.Take(256).Select(r => new DashboardHistory(r.AttemptId, r.Revision, r.Status, r.Outcome, r.Verification, r.UpdatedAt)).ToArray(),
            attempts.Count > PageLimit || history.Count > 256);
    }

    private static DashboardAttempt View(AttemptRow row, Guid version) => new(row.Id, row.Generation, row.Status,
        row.Outcome, row.Verification, row.Verification != VerificationStatus.NotChecked && row.VerificationProfileVersion == version, row.UpdatedAt);
}
