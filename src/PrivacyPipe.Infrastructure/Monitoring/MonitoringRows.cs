using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Application.Monitoring;

namespace PrivacyPipe.Infrastructure.Monitoring;

internal sealed class ScanScheduleRow
{
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public string SiteId { get; init; } = "";
    public Guid ProfileVersion { get; set; }
    public DateTimeOffset NextDueAt { get; set; }
    public ScanCadence Cadence { get; set; }
    public int MinimumScanDays { get; init; }
    public int AbsenceStreak { get; set; }
    public bool Paused { get; set; }
    public Guid? PendingRequest { get; set; }
    public DateTimeOffset? ClaimedAt { get; set; }
    public Guid? LastRequest { get; set; }
    public DiscoveryRunStatus? LastOutcome { get; set; }
    public DateTimeOffset? LastCompletedAt { get; set; }

    public ScanScheduleView View() => new(new(ProfileId), new(SiteId), NextDueAt, Cadence, MinimumScanDays,
        AbsenceStreak, Paused, PendingRequest, LastRequest, LastOutcome, LastCompletedAt);
}
