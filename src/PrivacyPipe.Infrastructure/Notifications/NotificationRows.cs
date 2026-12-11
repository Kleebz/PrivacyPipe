using PrivacyPipe.Application.Notifications;

namespace PrivacyPipe.Infrastructure.Notifications;

internal sealed class NotificationSettingsRow
{
    public Guid OwnerId { get; init; }
    public bool Enabled { get; set; }
    public string? FixtureRecipient { get; set; }
    public string TimeZoneId { get; set; } = "UTC";
    public int DailyMinute { get; set; }
    public DayOfWeek WeeklyDay { get; set; }

    public NotificationSettings Settings() => new(Enabled, FixtureRecipient, TimeZoneId, new(DailyMinute / 60, DailyMinute % 60), WeeklyDay);
}

internal sealed class NotificationDigestRow
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public NotificationKind Kind { get; init; }
    public string PeriodKey { get; init; } = "";
    public NotificationState State { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int PendingActions { get; init; }
    public int ExpiringActions { get; init; }
    public int Removed { get; init; }
    public int NoRecord { get; init; }
    public int OtherClosed { get; init; }
    public int EscalationReviewCases { get; init; }
    public NotificationSummary Summary() => new(Kind, PendingActions, ExpiringActions, Removed, NoRecord, OtherClosed, EscalationReviewCases);
    public NotificationReceipt Receipt() => new(Id, Summary(), State);
}
internal sealed class NotificationUrgencyRow
{
    public Guid ActionId { get; init; }
    public Guid OwnerId { get; init; }
    public Guid DigestId { get; init; }
}
