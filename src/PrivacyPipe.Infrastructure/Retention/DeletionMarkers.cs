using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Retention;
using PrivacyPipe.Infrastructure.Persistence;

namespace PrivacyPipe.Infrastructure.Retention;

internal sealed class DeletionMarkerRow
{
    public string Key { get; init; } = "";
    public DeletionMarkerKind Kind { get; init; }
    public DateTimeOffset PurgedAt { get; init; }

    public DeletionMarker Marker() => new(Key, Kind, PurgedAt);
}

internal static class DeletionMarkers
{
    // Hash only random opaque identifiers; no identity details or plaintext profile/attempt IDs are retained.
    public static string Profile(Guid owner, Guid profile) => Digest(1, owner, profile);
    public static string Attempt(Guid attempt) => Digest(2, attempt, Guid.Empty);

    private static string Digest(byte kind, Guid first, Guid second)
    {
        Span<byte> data = stackalloc byte[33];
        data[0] = kind;
        first.TryWriteBytes(data[1..17]);
        second.TryWriteBytes(data[17..]);
        return Convert.ToHexString(SHA256.HashData(data));
    }

    internal static Task<bool> HasProfileAsync(PrivacyPipeDbContext db, Guid owner, Guid profile, CancellationToken ct) =>
        db.Set<DeletionMarkerRow>().AnyAsync(row => row.Key == Profile(owner, profile) && row.Kind == DeletionMarkerKind.Profile, ct);

    internal static Task<bool> HasAttemptAsync(PrivacyPipeDbContext db, Guid attempt, CancellationToken ct) =>
        db.Set<DeletionMarkerRow>().AnyAsync(row => row.Key == Attempt(attempt) && row.Kind == DeletionMarkerKind.Attempt, ct);
}
