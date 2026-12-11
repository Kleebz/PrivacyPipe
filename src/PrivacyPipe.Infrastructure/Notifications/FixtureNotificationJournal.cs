using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Monitoring;
using PrivacyPipe.Application.Notifications;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Monitoring;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Review;

namespace PrivacyPipe.Infrastructure.Notifications;

public sealed class FixtureNotificationJournal(PrivacyPipeDbContext db, TimeProvider clock, RecurrenceThresholds? thresholds = null)
    : INotificationJournal
{
    public async Task<NotificationSettings?> FindSettingsAsync(OperatorId owner, CancellationToken ct) =>
        (await db.Set<NotificationSettingsRow>().AsNoTracking().SingleOrDefaultAsync(r => r.OwnerId == owner.Value, ct))?.Settings();

    public async Task ConfigureAsync(OperatorId owner, NotificationSettings settings, CancellationToken ct)
    {
        if (owner.IsEmpty) throw new ArgumentException("Operator required.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await new LocalPolicyJournal(db, clock, new()).LockGlobalAsync(ct);
        var row = await db.Set<NotificationSettingsRow>().SingleOrDefaultAsync(r => r.OwnerId == owner.Value, ct);
        if (row is null)
        {
            row = new() { OwnerId = owner.Value };
            db.Add(row);
        }
        else await db.Entry(row).ReloadAsync(ct);
        row.Enabled = settings.Enabled;
        row.FixtureRecipient = settings.FixtureRecipient;
        row.TimeZoneId = settings.TimeZoneId;
        row.DailyMinute = settings.DailyAt.Hour * 60 + settings.DailyAt.Minute;
        row.WeeklyDay = settings.WeeklyDay;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<ReservedNotification>> PrepareDueAsync(OperatorId owner, CancellationToken ct)
    {
        if (owner.IsEmpty) throw new ArgumentException("Operator required.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await new LocalPolicyJournal(db, clock, new()).LockGlobalAsync(ct);
        var config = await db.Set<NotificationSettingsRow>().AsNoTracking().SingleOrDefaultAsync(row => row.OwnerId == owner.Value, ct);
        if (config is null || !config.Enabled || config.FixtureRecipient is null) return [];
        var now = clock.GetUtcNow();
        var profiles = db.Set<ProfileRow>().Where(row => row.OwnerId == owner.Value && row.RevokedAt == null &&
            (row.Scope & ProfileScope.Removal) != 0);
        var pending = db.Set<PendingActionRow>().Where(row => row.OwnerId == owner.Value && row.Decision == null &&
            row.ExpiresAt > now && profiles.Any(p => p.Id == row.ProfileId && p.Version == row.ProfileVersion));
        int pendingCount = await pending.CountAsync(ct);
        int expiringCount = await pending.CountAsync(row => row.ExpiresAt <= now.AddDays(1), ct);
        List<ReservedNotification> deliveries = [];
        foreach (var slot in NotificationCalendar.Due(now, config.Settings()))
        {
            if (await db.Set<NotificationDigestRow>().AnyAsync(row => row.OwnerId == owner.Value && row.Kind == slot.Kind &&
                row.PeriodKey == slot.PeriodKey, ct)) continue;
            int removed = 0, noRecord = 0, other = 0, escalation = 0;
            if (slot.Kind == NotificationKind.WeeklyStatus)
            {
                var closed = db.Set<AttemptRow>().Where(row => row.OwnerId == owner.Value && row.Status == AttemptStatus.Closed &&
                    row.ClosedAt > now.AddDays(-7) && row.ClosedAt <= now && profiles.Any(p => p.Id == row.ProfileId));
                removed = await closed.CountAsync(r => r.Outcome == AttemptOutcome.Removed, ct);
                noRecord = await closed.CountAsync(r => r.Outcome == AttemptOutcome.NoRecord, ct);
                other = await closed.CountAsync(r => r.Outcome != AttemptOutcome.Removed && r.Outcome != AttemptOutcome.NoRecord, ct);
                int threshold = (thresholds ?? new()).EscalationAt;
                escalation = await db.Set<RecurrenceRow>().Where(r => r.OwnerId == owner.Value && profiles.Any(p => p.Id == r.ProfileId))
                    .GroupBy(r => r.CaseId).Where(group => group.Count() >= threshold).CountAsync(ct);
            }
            Add(new NotificationSummary(slot.Kind, pendingCount, expiringCount, removed, noRecord, other, escalation), slot.PeriodKey);
        }

        var newlyUrgent = await pending.Where(row => row.ExpiresAt <= now.AddDays(1) &&
            !db.Set<NotificationUrgencyRow>().Any(marker => marker.ActionId == row.Id))
            .OrderBy(row => row.ExpiresAt).ThenBy(row => row.Id).Take(100).Select(row => row.Id).ToArrayAsync(ct);
        if (newlyUrgent.Length > 0)
        {
            var id = Add(new(NotificationKind.UrgentReview, newlyUrgent.Length, newlyUrgent.Length, 0, 0, 0, 0),
                Guid.NewGuid().ToString("N"));
            foreach (var action in newlyUrgent)
                db.Add(new NotificationUrgencyRow { ActionId = action, OwnerId = owner.Value, DigestId = id });
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return deliveries;

        Guid Add(NotificationSummary summary, string period)
        {
            var row = new NotificationDigestRow
            {
                Id = Guid.NewGuid(),
                OwnerId = owner.Value,
                Kind = summary.Kind,
                PeriodKey = period,
                CreatedAt = now,
                State = NotificationState.Reserved,
                PendingActions = summary.PendingActions,
                ExpiringActions = summary.ExpiringActions,
                Removed = summary.Removed,
                NoRecord = summary.NoRecord,
                OtherClosed = summary.OtherClosed,
                EscalationReviewCases = summary.EscalationReviewCases
            };
            db.Add(row);
            deliveries.Add(new(row.Id, new FixtureNotification(config.FixtureRecipient!, summary)));
            return row.Id;
        }
    }

    public async Task<NotificationReceipt?> CompleteAsync(OperatorId owner, Guid id, NotificationState state, CancellationToken ct)
    {
        if (state is not (NotificationState.DeliveredFixture or NotificationState.Failed or NotificationState.Unavailable))
            throw new ArgumentException("Invalid fixture notification result.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await new LocalPolicyJournal(db, clock, new()).LockGlobalAsync(ct);
        var row = await db.Set<NotificationDigestRow>().SingleOrDefaultAsync(row => row.OwnerId == owner.Value && row.Id == id, ct);
        if (row is null) return null;
        await db.Entry(row).ReloadAsync(ct);
        if (row.State != NotificationState.Reserved) return row.Receipt();
        row.State = state;
        row.CompletedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return row.Receipt();
    }
}
