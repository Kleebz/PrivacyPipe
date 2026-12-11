namespace PrivacyPipe.Application.Retention;

public enum RetentionClass { RawDiscovery = 1, DebugLog, Screenshot, TemporaryIdentityDocument, MinimizedHistory, ProtectedCorrespondence, EncryptedBackup }

public sealed record RetentionSettings
{
    public RetentionSettings(int screenshotDays = 7, int backupDays = 30)
    {
        if (screenshotDays is < 1 or > 90 || backupDays is < 1 or > 365)
            throw new ArgumentException("Invalid retention window.");
        ScreenshotDays = screenshotDays;
        BackupDays = backupDays;
    }
    public int ScreenshotDays { get; }
    public int BackupDays { get; }
}

public static class RetentionPolicy
{
    public static DateTimeOffset? ExpiresAt(RetentionClass category, DateTimeOffset createdAt,
        RetentionSettings settings, DateTimeOffset? purposeCompletedAt = null)
    {
        if (purposeCompletedAt < createdAt) throw new ArgumentException("Invalid completion timestamp.");
        return category switch
        {
            RetentionClass.RawDiscovery => createdAt.AddDays(90),
            RetentionClass.DebugLog => createdAt.AddDays(30),
            RetentionClass.Screenshot => createdAt.AddDays(settings.ScreenshotDays),
            RetentionClass.TemporaryIdentityDocument => purposeCompletedAt is { } completed && completed < createdAt.AddDays(7)
                ? completed : createdAt.AddDays(7),
            RetentionClass.EncryptedBackup => createdAt.AddDays(settings.BackupDays),
            RetentionClass.MinimizedHistory or RetentionClass.ProtectedCorrespondence => null,
            _ => throw new ArgumentException("Unknown retention category.")
        };
    }

    public static bool IsExpired(RetentionClass category, DateTimeOffset createdAt, DateTimeOffset now,
        RetentionSettings settings, bool onHold = false, DateTimeOffset? purposeCompletedAt = null) =>
        !onHold && ExpiresAt(category, createdAt, settings, purposeCompletedAt) is { } expiry && expiry <= now;
}

public enum PurgeStatus { Purged = 1, AlreadyPurged, Denied, VersionConflict }
public sealed record PurgeResult(PurgeStatus Status, DateTimeOffset? PurgedAt = null);
public enum DeletionMarkerKind { Profile = 1, Attempt }
public sealed record DeletionMarker(string Key, DeletionMarkerKind Kind, DateTimeOffset PurgedAt);
public sealed record DeletionManifest(IReadOnlyList<DeletionMarker> Markers);

public enum ExportStatus { Exported = 1, Denied, TooLarge }
public sealed class ProfileExportResult(ExportStatus status, Guid? exportId = null, byte[]? encrypted = null)
{
    public ExportStatus Status { get; } = status;
    public Guid? ExportId { get; } = exportId;
    public byte[]? Encrypted { get; } = encrypted;
    public override string ToString() => $"ProfileExportResult ({Status}) [redacted]";
}
