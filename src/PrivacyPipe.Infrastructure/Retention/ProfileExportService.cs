using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Application.Retention;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Audit;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Monitoring;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Review;

namespace PrivacyPipe.Infrastructure.Retention;

/// <summary>Explicit local export of one active owner-scoped profile, protected with a distinct authenticated purpose.</summary>
public sealed class ProfileExportService(PrivacyPipeDbContext db, AuthenticatedPayloadProtector protector, TimeProvider clock)
{
    private const int MaxRows = 256;
    private const int MaxBytes = 128 * 1024;

    public async Task<ProfileExportResult> ExportAsync(OperatorId owner, ProfileId profile, CancellationToken ct)
    {
        if (owner.IsEmpty || profile.IsEmpty) return new(ExportStatus.Denied);
        Guid export = Guid.NewGuid();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var row = await db.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles WHERE "Id"={profile.Value} AND "OwnerId"={owner.Value} AND "RevokedAt" IS NULL FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        if (row is null || await DeletionMarkers.HasProfileAsync(db, owner.Value, profile.Value, ct))
        {
            await AccessAudit.RecordAsync(db, clock, owner, profile, export, AccessOperation.ProfileExport, AccessOutcome.Denied, ct);
            await tx.CommitAsync(ct);
            return new(ExportStatus.Denied);
        }
        var evidence = await db.Set<EvidenceRow>().AsNoTracking().Where(r => r.OwnerId == owner.Value && r.ProfileId == profile.Value)
            .OrderBy(r => r.Id).Take(MaxRows + 1).ToListAsync(ct);
        var findings = await db.Set<DiscoveryObservationRow>().AsNoTracking().Where(r => r.OwnerId == owner.Value && r.ProfileId == profile.Value)
            .OrderBy(r => r.ObservationId).Take(MaxRows + 1).ToListAsync(ct);
        var runs = await db.Set<DiscoveryRunRow>().AsNoTracking().Where(r => r.OwnerId == owner.Value && r.ProfileId == profile.Value)
            .OrderBy(r => r.RequestId).Take(MaxRows + 1).ToListAsync(ct);
        var cases = await db.Set<CaseRow>().AsNoTracking().Where(r => r.OwnerId == owner.Value && r.ProfileId == profile.Value)
            .OrderBy(r => r.Id).Take(MaxRows + 1).ToListAsync(ct);
        var attempts = await db.Set<AttemptRow>().AsNoTracking().Where(r => r.OwnerId == owner.Value && r.ProfileId == profile.Value)
            .OrderBy(r => r.Id).Take(MaxRows + 1).ToListAsync(ct);
        var attemptIds = attempts.Select(r => r.Id).ToArray();
        var history = await db.Set<AttemptHistoryRow>().AsNoTracking().Where(r => attemptIds.Contains(r.AttemptId))
            .OrderBy(r => r.AttemptId).ThenBy(r => r.Revision).Take(MaxRows + 1).ToListAsync(ct);
        var reviews = await db.Set<PendingActionRow>().AsNoTracking().Where(r => r.OwnerId == owner.Value && r.ProfileId == profile.Value)
            .OrderBy(r => r.Id).Take(MaxRows + 1).ToListAsync(ct);
        var recurrences = await db.Set<RecurrenceRow>().AsNoTracking().Where(r => r.OwnerId == owner.Value && r.ProfileId == profile.Value)
            .OrderBy(r => r.AttemptId).Take(MaxRows + 1).ToListAsync(ct);
        if (new[] { evidence.Count, findings.Count, runs.Count, cases.Count, attempts.Count, history.Count, reviews.Count, recurrences.Count }.Any(count => count > MaxRows))
        {
            await AccessAudit.RecordAsync(db, clock, owner, profile, export, AccessOperation.ProfileExport, AccessOutcome.Failed, ct);
            await tx.CommitAsync(ct);
            return new(ExportStatus.TooLarge);
        }
        try
        {
            var details = Decode(protector.Unprotect(owner, profile, row.ProtectedPayload), bytes =>
                JsonSerializer.Deserialize<ProfileDetails>(bytes) ?? throw new ProtectedStorageException("Invalid protected details."));
            var references = evidence.Select(item => new
            {
                item.Id,
                item.Category,
                item.CreatedAt,
                Reference = Decode(protector.UnprotectEvidence(owner, profile, item.Id, item.ProtectedPayload), Encoding.UTF8.GetString)
            }).ToArray();
            var observations = findings.Select(item => new
            {
                item.SiteId,
                item.ProfileVersion,
                Finding = Decode(protector.UnprotectDiscovery(owner, profile, new(item.SiteId), item.ObservationId, item.ProfileVersion, item.ProtectedEvidence),
                    bytes => JsonSerializer.Deserialize<DiscoveryFinding>(bytes) ?? throw new ProtectedStorageException("Invalid protected finding."))
            }).ToArray();
            var payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                Format = 1,
                Metadata = row.Metadata(),
                Details = details,
                Evidence = references,
                Observations = observations,
                Runs = runs.Select(r => r.Summary()).ToArray(),
                Cases = cases,
                Attempts = attempts,
                History = history,
                Reviews = reviews.Select(r => r.Detail(clock.GetUtcNow())).ToArray(),
                Recurrences = recurrences.Select(r => r.Incident()).ToArray()
            });
            try
            {
                if (payload.Length > MaxBytes)
                {
                    await AccessAudit.RecordAsync(db, clock, owner, profile, export, AccessOperation.ProfileExport, AccessOutcome.Failed, ct);
                    await tx.CommitAsync(ct);
                    return new(ExportStatus.TooLarge);
                }
                byte[] encrypted = protector.ProtectExport(owner, profile, export, payload);
                await AccessAudit.RecordAsync(db, clock, owner, profile, export, AccessOperation.ProfileExport, AccessOutcome.Allowed, ct);
                await tx.CommitAsync(ct);
                return new(ExportStatus.Exported, export, encrypted);
            }
            finally { CryptographicOperations.ZeroMemory(payload); }
        }
        catch (Exception error) when (error is ProtectedStorageException or JsonException)
        {
            await AccessAudit.RecordAsync(db, clock, owner, profile, export, AccessOperation.ProfileExport, AccessOutcome.Failed, ct);
            await tx.CommitAsync(ct);
            throw new ProtectedStorageException("Protected export could not be prepared.");
        }
    }

    private static T Decode<T>(byte[] bytes, Func<byte[], T> decode)
    {
        try { return decode(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}
