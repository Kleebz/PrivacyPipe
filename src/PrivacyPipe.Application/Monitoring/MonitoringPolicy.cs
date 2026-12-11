using System.Buffers.Binary;
using System.Security.Cryptography;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Monitoring;

public enum ScanCadence { Regular = 1, Verification, FirstRecurrence, RepeatedRecurrence, ConsistentlyAbsent }
public sealed record ScanDue(DateTimeOffset At, ScanCadence Cadence);

/// <summary>Deterministic local calendar proposals; never permission to fetch or contact.</summary>
public static class MonitoringPolicy
{
    public static int NextAbsenceStreak(int previous, DiscoveryRunStatus outcome)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(previous);
        return outcome == DiscoveryRunStatus.NoRecord ? Math.Min(previous + 1L, 3) switch
        {
            1 => 1,
            2 => 2,
            _ => 3,
        } : 0;
    }

    public static ScanDue After(DateTimeOffset anchor, int minimumScanDays, int absenceStreak, int recurrences,
        bool verification, Guid jitterKey, RecurrenceThresholds? thresholds = null)
    {
        if (minimumScanDays is < 1 or > 365 || absenceStreak is < 0 or > 3 || recurrences < 0 || jitterKey == Guid.Empty)
            throw new ArgumentException("Invalid local monitoring cadence.");
        var cadence = verification ? ScanCadence.Verification :
            recurrences >= (thresholds ?? new()).RepeatAt ? ScanCadence.RepeatedRecurrence :
            recurrences > 0 ? ScanCadence.FirstRecurrence :
            absenceStreak >= 2 ? ScanCadence.ConsistentlyAbsent : ScanCadence.Regular;
        int days = cadence switch
        {
            ScanCadence.Verification or ScanCadence.FirstRecurrence => 14,
            ScanCadence.RepeatedRecurrence => 7,
            ScanCadence.ConsistentlyAbsent => absenceStreak >= 3 ? 90 : 60,
            _ => 30,
        };
        days = Math.Max(days, minimumScanDays);
        // Stable nonnegative jitter of up to a day, bounded by the 90-day proposal or stricter reviewed minimum.
        int minutes = (int)(BinaryPrimitives.ReadUInt32LittleEndian(SHA256.HashData(jitterKey.ToByteArray())) % 1441);
        var interval = TimeSpan.FromDays(days) + TimeSpan.FromMinutes(minutes);
        interval = interval > TimeSpan.FromDays(Math.Max(90, minimumScanDays))
            ? TimeSpan.FromDays(Math.Max(90, minimumScanDays)) : interval;
        return new(anchor + interval, cadence);
    }
}

public sealed record ScanScheduleView(ProfileId Profile, BrokerSiteId Site, DateTimeOffset NextDueAt,
    ScanCadence Cadence, int MinimumScanDays, int AbsenceStreak, bool Paused, Guid? PendingRequest,
    Guid? LastRequest, DiscoveryRunStatus? LastOutcome, DateTimeOffset? LastCompletedAt);

public enum ScanClaimStatus { Claimed = 1, AlreadyPending, NotDue, Paused, Denied }
public sealed record ScanClaim(ScanClaimStatus Status, ScanScheduleView? Schedule = null);
public enum ScanCompletionStatus { Completed = 1, AlreadyCompleted, MissingRun, Paused, Denied }
public sealed record ScanCompletion(ScanCompletionStatus Status, ScanScheduleView? Schedule = null, int Attached = 0);
