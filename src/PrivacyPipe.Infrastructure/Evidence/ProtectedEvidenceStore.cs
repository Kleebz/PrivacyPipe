using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Evidence;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Audit;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Evidence;

public sealed class ProtectedEvidenceStore(PrivacyPipeDbContext context, AuthenticatedPayloadProtector protector,
    TimeProvider clock) : IEvidenceReferenceStore
{
    public async Task<EvidenceId?> AddAsync(OperatorId owner, ProfileId profileId, EvidenceCategory category,
        string reference, CancellationToken cancellationToken = default)
    {
        ValidateIds(owner, profileId);
        var id = EvidenceId.New();
        var evidence = new EvidenceReference(id, profileId, category, reference, clock.GetUtcNow());
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        // Lock the authorized profile for this short transaction, so revoke and creation serialize.
        var active = await context.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles
            WHERE "OwnerId" = {owner.Value} AND "Id" = {profileId.Value} AND "RevokedAt" IS NULL
            FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (active is null)
        {
            await AccessAudit.RecordAsync(context, clock, owner, profileId, id.Value,
                AccessOperation.EvidenceCreate, AccessOutcome.Denied, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        byte[] plaintext = Encoding.UTF8.GetBytes(evidence.Reference);
        byte[] payload;
        try
        {
            payload = protector.ProtectEvidence(owner, profileId, id.Value, plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        context.Set<EvidenceRow>().Add(new EvidenceRow
        {
            Id = id.Value,
            OwnerId = owner.Value,
            ProfileId = profileId.Value,
            Category = category,
            CreatedAt = evidence.CreatedAt,
            ProtectedPayload = payload,
        });
        await AccessAudit.RecordAsync(context, clock, owner, profileId, id.Value, AccessOperation.EvidenceCreate,
            AccessOutcome.Allowed, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return id;
    }

    public async Task<EvidenceReference?> GetAsync(OperatorId owner, ProfileId profileId, EvidenceId id,
        CancellationToken cancellationToken = default)
    {
        ValidateIds(owner, profileId);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Evidence identifier is required.");
        }

        var row = await context.Set<EvidenceRow>().AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == id.Value && row.OwnerId == owner.Value && row.ProfileId == profileId.Value &&
                context.Set<ProfileRow>().Any(profile => profile.Id == row.ProfileId &&
                    profile.OwnerId == row.OwnerId && profile.RevokedAt == null), cancellationToken);
        if (row is null)
        {
            await AccessAudit.RecordAsync(context, clock, owner, profileId, id.Value, AccessOperation.EvidenceRead,
                AccessOutcome.Denied, cancellationToken);
            return null;
        }

        EvidenceReference reference;
        try
        {
            byte[] plaintext = protector.UnprotectEvidence(owner, profileId, id.Value, row.ProtectedPayload);
            try
            {
                reference = new EvidenceReference(id, profileId, row.Category, Encoding.UTF8.GetString(plaintext),
                    row.CreatedAt);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
        catch (Exception error) when (error is ProtectedStorageException or ArgumentException)
        {
            await AccessAudit.RecordAsync(context, clock, owner, profileId, id.Value, AccessOperation.EvidenceRead,
                AccessOutcome.Failed, cancellationToken);
            throw new ProtectedStorageException("Protected evidence could not be read.");
        }

        await AccessAudit.RecordAsync(context, clock, owner, profileId, id.Value, AccessOperation.EvidenceRead,
            AccessOutcome.Allowed, cancellationToken);
        return reference;
    }

    private static void ValidateIds(OperatorId owner, ProfileId profileId)
    {
        if (owner.IsEmpty || profileId.IsEmpty)
        {
            throw new ArgumentException("Operator and profile identifiers are required.");
        }
    }
}
