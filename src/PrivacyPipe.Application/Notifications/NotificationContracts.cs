using System.Globalization;
using System.Net.Mail;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Notifications;

public enum NotificationKind { DailyActions = 1, WeeklyStatus, UrgentReview }
public enum NotificationState { Reserved = 1, DeliveredFixture, Failed, Unavailable }

public sealed class NotificationSettings
{
    public NotificationSettings(bool enabled, string? fixtureRecipient, string timeZoneId, TimeOnly dailyAt, DayOfWeek weeklyDay)
    {
        if (!Enum.IsDefined(weeklyDay) || string.IsNullOrEmpty(timeZoneId) || timeZoneId.Length > 100 ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _) ||
            (fixtureRecipient is not null && (!MailAddress.TryCreate(fixtureRecipient, out var address) ||
                address.Address != fixtureRecipient || address.Host.Length <= 8 || !address.Host.EndsWith(".invalid", StringComparison.Ordinal) ||
                fixtureRecipient.Length > 254)))
            throw new ArgumentException("Invalid fictional notification configuration.");
        Enabled = enabled;
        FixtureRecipient = fixtureRecipient;
        TimeZoneId = timeZoneId;
        DailyAt = new TimeOnly(dailyAt.Hour, dailyAt.Minute);
        WeeklyDay = weeklyDay;
    }
    public bool Enabled { get; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? FixtureRecipient { get; }
    public string TimeZoneId { get; }
    public TimeOnly DailyAt { get; }
    public DayOfWeek WeeklyDay { get; }
    public override string ToString() => "NotificationSettings [redacted]";
}

public sealed record NotificationSlot(NotificationKind Kind, string PeriodKey);

public static class NotificationCalendar
{
    public static IReadOnlyList<NotificationSlot> Due(DateTimeOffset now, NotificationSettings settings)
    {
        if (!settings.Enabled || settings.FixtureRecipient is null) return [];
        var local = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZoneId));
        DateOnly day = DateOnly.FromDateTime(local.DateTime);
        var localTime = TimeOnly.FromDateTime(local.DateTime);
        List<NotificationSlot> slots = [];
        if (localTime >= settings.DailyAt)
            slots.Add(new(NotificationKind.DailyActions, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        int daysSinceMonday = ((int)day.DayOfWeek + 6) % 7;
        var weekStart = day.AddDays(-daysSinceMonday);
        var weekly = weekStart.AddDays(((int)settings.WeeklyDay + 6) % 7);
        if (day > weekly || (day == weekly && localTime >= settings.DailyAt))
            slots.Add(new(NotificationKind.WeeklyStatus, weekStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        return slots;
    }
}

/// <summary>Aggregate-only default payload; no names, identifiers, broker URLs, or evidence pointers.</summary>
public sealed record NotificationSummary(NotificationKind Kind, int PendingActions, int ExpiringActions,
    int Removed, int NoRecord, int OtherClosed, int EscalationReviewCases);

public sealed class FixtureNotification(string recipient, NotificationSummary summary)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Recipient { get; } = recipient;
    public NotificationSummary Summary { get; } = summary;
    public override string ToString() => "FixtureNotification [redacted]";
}

public sealed record ReservedNotification(Guid Id, FixtureNotification Envelope);
public sealed record NotificationReceipt(Guid Id, NotificationSummary Summary, NotificationState State);

public interface IFixtureNotifier
{
    Task<NotificationState> DeliverAsync(FixtureNotification notification, CancellationToken ct);
}
public interface INotificationJournal
{
    Task<IReadOnlyList<ReservedNotification>> PrepareDueAsync(OperatorId owner, CancellationToken ct);
    Task<NotificationReceipt?> CompleteAsync(OperatorId owner, Guid id, NotificationState state, CancellationToken ct);
}

/// <summary>Explicit fixture delivery; a failed or unacknowledged reservation is never retried automatically.</summary>
public sealed class NotificationCoordinator(INotificationJournal journal, IFixtureNotifier? notifier)
{
    public async Task<IReadOnlyList<NotificationReceipt>> RunDueAsync(OperatorId owner, CancellationToken ct)
    {
        if (notifier is null) return [];
        var due = await journal.PrepareDueAsync(owner, ct);
        List<NotificationReceipt> receipts = [];
        foreach (var item in due)
        {
            NotificationState result;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                result = await notifier.DeliverAsync(item.Envelope, timeout.Token).WaitAsync(timeout.Token);
                if (result is not (NotificationState.DeliveredFixture or NotificationState.Failed or NotificationState.Unavailable))
                    result = NotificationState.Failed;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { result = NotificationState.Failed; }
            var receipt = await journal.CompleteAsync(owner, item.Id, result, ct);
            if (receipt is not null) receipts.Add(receipt);
        }
        return receipts;
    }
}

/// <summary>Initial email option is deliberately memory-only and cannot send mail.</summary>
public sealed class FixtureEmailNotifier : IFixtureNotifier
{
    private readonly List<NotificationSummary> delivered = [];
    public IReadOnlyList<NotificationSummary> Delivered => delivered.AsReadOnly();

    public Task<NotificationState> DeliverAsync(FixtureNotification notification, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!MailAddress.TryCreate(notification.Recipient, out var address) ||
            address.Address != notification.Recipient || !address.Host.EndsWith(".invalid", StringComparison.Ordinal))
            return Task.FromResult(NotificationState.Unavailable);
        delivered.Add(notification.Summary);
        return Task.FromResult(NotificationState.DeliveredFixture);
    }
}
