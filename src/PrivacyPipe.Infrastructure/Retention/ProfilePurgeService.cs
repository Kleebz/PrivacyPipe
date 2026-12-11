using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Retention;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Agents;
using PrivacyPipe.Infrastructure.Audit;
using PrivacyPipe.Infrastructure.Browser;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Mail.Outlook;
using PrivacyPipe.Infrastructure.Monitoring;
using PrivacyPipe.Infrastructure.Notifications;
using PrivacyPipe.Infrastructure.Outbox;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Recovery;
using PrivacyPipe.Infrastructure.Review;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Retention;

/// <summary>Explicit operator-confirmed, version-bound local purge. No scheduler or public endpoint invokes it.</summary>
public sealed class ProfilePurgeService(PrivacyPipeDbContext db, TimeProvider clock, ProtectedDeletionManifestFile? manifestFile = null)
{
    public bool HasIndependentManifest => manifestFile is not null;

    public async Task<PurgeResult> PurgeAsync(OperatorId owner, ProfileId profile, Guid expectedVersion,
        bool confirmed, CancellationToken ct)
    {
        if (!confirmed || owner.IsEmpty || profile.IsEmpty || expectedVersion == Guid.Empty)
            return new(PurgeStatus.Denied);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await new LocalPolicyJournal(db, clock, new()).LockGlobalAsync(ct);
        var current = await db.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles WHERE "OwnerId"={owner.Value} AND "Id"={profile.Value} FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        var key = DeletionMarkers.Profile(owner.Value, profile.Value);
        var marker = await db.Set<DeletionMarkerRow>().AsNoTracking().SingleOrDefaultAsync(row => row.Key == key, ct);
        if (current is null)
            return marker is null ? new(PurgeStatus.Denied) : new(PurgeStatus.AlreadyPurged, marker.PurgedAt);
        if (current.Version != expectedVersion) return new(PurgeStatus.VersionConflict);
        var now = marker?.PurgedAt ?? clock.GetUtcNow();
        await PurgeLockedAsync(owner.Value, profile.Value, now, ct);
        if (manifestFile is not null)
            await manifestFile.MergeAsync(await ReadManifestAsync(ct), ct);
        await tx.CommitAsync(ct);
        return new(PurgeStatus.Purged, now);
    }

    // Trusted local recovery uses a separately retained manifest; no public or automatic restore path.
    public async Task<DeletionManifest> ReadManifestAsync(CancellationToken ct)
    {
        var rows = await db.Set<DeletionMarkerRow>().AsNoTracking().OrderBy(row => row.Key).ToListAsync(ct);
        return new(rows.Select(row => row.Marker()).ToArray());
    }

    internal async Task PurgeLockedAsync(Guid owner, Guid profile, DateTimeOffset now, CancellationToken ct)
    {
        var attempts = db.Set<AttemptRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile);
        var attemptIds = attempts.Select(row => row.Id);
        var intents = db.Set<ActionIntentRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile);
        var intentIds = intents.Select(row => row.Id);
        var pending = db.Set<PendingActionRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile);
        var pendingIds = pending.Select(row => row.Id);
        var markers = (await attemptIds.ToListAsync(ct)).Select(id => new DeletionMarkerRow
        {
            Key = DeletionMarkers.Attempt(id),
            Kind = DeletionMarkerKind.Attempt,
            PurgedAt = now
        }).Append(new() { Key = DeletionMarkers.Profile(owner, profile), Kind = DeletionMarkerKind.Profile, PurgedAt = now });
        foreach (var marker in markers)
            if (!await db.Set<DeletionMarkerRow>().AnyAsync(row => row.Key == marker.Key, ct))
                db.Add(marker);
        await db.SaveChangesAsync(ct);

        // Dependency order: remove references before their principals; the transaction is all-or-nothing.
        await db.Set<NotificationUrgencyRow>().Where(row => row.OwnerId == owner && pendingIds.Contains(row.ActionId)).ExecuteDeleteAsync(ct);
        await db.Set<IncomingFixtureRow>().Where(row => row.ActionId != null && intentIds.Contains(row.ActionId.Value)).ExecuteDeleteAsync(ct);
        await db.Set<OutlookSubmissionRow>().Where(row => intentIds.Contains(row.ActionId)).ExecuteDeleteAsync(ct);
        await db.Set<AgentUsageRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await db.Set<BrowserTaskRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await pending.ExecuteDeleteAsync(ct);
        await db.Set<RecurrenceRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await db.Set<SyntheticEventRow>().Where(row => attemptIds.Contains(row.AttemptId)).ExecuteDeleteAsync(ct);
        await db.Set<SyntheticPlanRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await db.Set<IntentEventRow>().Where(row => intentIds.Contains(row.IntentId)).ExecuteDeleteAsync(ct);
        await intents.ExecuteDeleteAsync(ct);
        await db.Set<PolicyDecisionRow>().Where(row => row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await db.Set<AttemptControlRow>().Where(row => attemptIds.Contains(row.AttemptId)).ExecuteDeleteAsync(ct);
        await db.Set<AttemptHistoryRow>().Where(row => attemptIds.Contains(row.AttemptId)).ExecuteDeleteAsync(ct);
        await db.Set<CaseObservationRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await attempts.ExecuteDeleteAsync(ct);
        await db.Set<CaseRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await db.Set<ScanScheduleRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await db.Set<DiscoveryRunObservationRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await db.Set<DiscoveryObservationRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await db.Set<DiscoveryRunRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await db.Set<EvidenceRow>().Where(row => row.OwnerId == owner && row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await db.Set<AccessAuditRow>().Where(row => row.ProfileId == profile).ExecuteDeleteAsync(ct);
        await db.Set<ProfileRow>().Where(row => row.OwnerId == owner && row.Id == profile).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
    }
}
