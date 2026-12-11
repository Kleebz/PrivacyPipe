using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Retention;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Retention;

namespace PrivacyPipe.Infrastructure.Recovery;

/// <summary>Trusted offline recovery operation. The caller authenticates the independent current manifest before merging it.</summary>
public sealed class DeletionReconciler(PrivacyPipeDbContext db, TimeProvider clock)
{
    public async Task<int> ReconcileAsync(DeletionManifest manifest, CancellationToken ct)
    {
        if (manifest.Markers.Count > 100000 || manifest.Markers.Any(m => m.Key is not { Length: 64 } ||
            m.Key.Any(c => !char.IsAsciiHexDigit(c)) || m.Key != m.Key.ToUpperInvariant() ||
            !Enum.IsDefined(m.Kind) || m.PurgedAt > clock.GetUtcNow()) ||
            manifest.Markers.Select(m => m.Key).Distinct(StringComparer.Ordinal).Count() != manifest.Markers.Count)
            throw new ArgumentException("Invalid authenticated recovery manifest.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var paused = await new LocalPolicyJournal(db, clock, new()).LockGlobalAsync(ct);
        if (!paused.Paused) throw new InvalidOperationException("Restore reconciliation requires global pause and stopped workers.");

        var existing = await db.Set<DeletionMarkerRow>().AsNoTracking().ToDictionaryAsync(row => row.Key, ct);
        foreach (var marker in manifest.Markers)
        {
            if (existing.TryGetValue(marker.Key, out var old))
            {
                if (old.Kind != marker.Kind) throw new InvalidOperationException("Conflicting deletion marker.");
                continue;
            }
            db.Add(new DeletionMarkerRow { Key = marker.Key, Kind = marker.Kind, PurgedAt = marker.PurgedAt.ToUniversalTime() });
        }
        await db.SaveChangesAsync(ct);
        var profileMarkers = await db.Set<DeletionMarkerRow>().AsNoTracking().Where(row => row.Kind == DeletionMarkerKind.Profile)
            .ToDictionaryAsync(row => row.Key, ct);
        var profiles = await db.Set<ProfileRow>().AsNoTracking().Select(row => new { row.OwnerId, row.Id }).ToListAsync(ct);
        int removed = 0;
        foreach (var profile in profiles)
        {
            if (!profileMarkers.TryGetValue(DeletionMarkers.Profile(profile.OwnerId, profile.Id), out var marker)) continue;
            var locked = await db.Set<ProfileRow>().FromSqlInterpolated($"""
                SELECT * FROM privacypipe.profiles WHERE "Id"={profile.Id} AND "OwnerId"={profile.OwnerId} FOR UPDATE
                """).AsNoTracking().SingleOrDefaultAsync(ct);
            if (locked is null) continue;
            await new ProfilePurgeService(db, clock).PurgeLockedAsync(profile.OwnerId, profile.Id, marker.PurgedAt, ct);
            removed++;
        }
        await tx.CommitAsync(ct);
        return removed;
    }
}
