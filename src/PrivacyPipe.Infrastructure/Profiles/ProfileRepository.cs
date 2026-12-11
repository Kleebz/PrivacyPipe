using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Audit;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Retention;

namespace PrivacyPipe.Infrastructure.Profiles;

public sealed class ProfileRepository(PrivacyPipeDbContext context, IProfilePayloadProtector protector, TimeProvider clock)
    : IProfileRepository
{
    public async Task AddAsync(Profile profile, CancellationToken cancellationToken)
    {
        var metadata = profile.Metadata;
        if (await DeletionMarkers.HasProfileAsync(context, metadata.Owner.Value, metadata.Id.Value, cancellationToken))
            throw new InvalidOperationException("Purged profile identifiers cannot be reused.");
        context.Set<ProfileRow>().Add(new ProfileRow
        {
            Id = metadata.Id.Value,
            OwnerId = metadata.Owner.Value,
            Kind = metadata.Kind,
            Scope = metadata.Scope,
            AuthorizedAt = metadata.AuthorizedAt,
            UpdatedAt = metadata.UpdatedAt,
            RevokedAt = metadata.RevokedAt,
            Version = metadata.Version,
            ProtectedPayload = Protect(profile),
        });
        await AccessAudit.RecordAsync(context, clock, metadata.Owner, metadata.Id, metadata.Id.Value,
            AccessOperation.ProfileCreate, AccessOutcome.Allowed, cancellationToken);
    }

    public async Task<ProfileMetadata?> FindMetadataAsync(OperatorId owner, ProfileId id, CancellationToken cancellationToken)
    {
        var row = await MetadataRows(Owned(owner).Where(row => row.Id == id.Value)).SingleOrDefaultAsync(cancellationToken);
        return row?.Metadata();
    }

    public async Task<IReadOnlyList<ProfileMetadata>> ListAsync(OperatorId owner, int offset, int limit,
        CancellationToken cancellationToken)
    {
        var rows = await MetadataRows(Owned(owner).OrderBy(row => row.Id).Skip(offset).Take(limit))
            .ToListAsync(cancellationToken);
        return rows.Select(row => row.Metadata()).ToArray();
    }

    public async Task<Profile?> FindActiveAsync(OperatorId owner, ProfileId id, ProfileScope requiredScope,
        CancellationToken cancellationToken)
    {
        var row = await Owned(owner).SingleOrDefaultAsync(row => row.Id == id.Value &&
            row.RevokedAt == null && (row.Scope & requiredScope) == requiredScope, cancellationToken);
        if (row is null)
        {
            await AccessAudit.RecordAsync(context, clock, owner, id, id.Value, AccessOperation.ProfileRead,
                AccessOutcome.Denied, cancellationToken);
            return null;
        }

        Profile profile;
        try
        {
            byte[] plaintext = protector.Unprotect(owner, id, row.ProtectedPayload);
            try
            {
                var details = JsonSerializer.Deserialize<ProfileDetails>(plaintext)
                    ?? throw new ProtectedStorageException("Stored profile details are invalid.");
                profile = new Profile(row.Metadata(), details);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
        catch (Exception error) when (error is ProtectedStorageException or JsonException or ArgumentException)
        {
            await AccessAudit.RecordAsync(context, clock, owner, id, id.Value, AccessOperation.ProfileRead,
                AccessOutcome.Failed, cancellationToken);
            throw new ProtectedStorageException("Protected profile could not be read.");
        }

        await AccessAudit.RecordAsync(context, clock, owner, id, id.Value, AccessOperation.ProfileRead,
            AccessOutcome.Allowed, cancellationToken);
        return profile;
    }

    public async Task<bool> ReplaceAsync(Profile profile, Guid expectedVersion, CancellationToken cancellationToken)
    {
        var metadata = profile.Metadata;
        byte[] payload = Protect(profile);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        int updated = await Owned(metadata.Owner)
            .Where(row => row.Id == metadata.Id.Value && row.RevokedAt == null && row.Version == expectedVersion)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.ProtectedPayload, payload)
                .SetProperty(row => row.UpdatedAt, metadata.UpdatedAt)
                .SetProperty(row => row.Version, metadata.Version), cancellationToken);
        await AccessAudit.RecordAsync(context, clock, metadata.Owner, metadata.Id, metadata.Id.Value,
            AccessOperation.ProfileUpdate, updated == 1 ? AccessOutcome.Allowed : AccessOutcome.Denied, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return updated == 1;
    }

    public async Task RevokeAsync(OperatorId owner, ProfileId id, DateTimeOffset now, Guid newVersion,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        // Revocation wins over racing edits; a stale edit cannot write a revoked row.
        int updated = await Owned(owner).Where(row => row.Id == id.Value && row.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.RevokedAt, row => row.UpdatedAt > now ? row.UpdatedAt : now)
                .SetProperty(row => row.UpdatedAt, row => row.UpdatedAt > now ? row.UpdatedAt : now)
                .SetProperty(row => row.Version, newVersion), cancellationToken);
        await AccessAudit.RecordAsync(context, clock, owner, id, id.Value, AccessOperation.ProfileRevoke,
            updated == 1 ? AccessOutcome.Allowed : AccessOutcome.Denied, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private IQueryable<ProfileRow> Owned(OperatorId owner) =>
        context.Set<ProfileRow>().AsNoTracking().Where(row => row.OwnerId == owner.Value);

    // Explicit metadata-only projection keeps identifying payloads out of list/authorization queries.
    private static IQueryable<ProfileRow> MetadataRows(IQueryable<ProfileRow> query) =>
        query.Select(row => new ProfileRow
        {
            Id = row.Id,
            OwnerId = row.OwnerId,
            Kind = row.Kind,
            Scope = row.Scope,
            AuthorizedAt = row.AuthorizedAt,
            UpdatedAt = row.UpdatedAt,
            RevokedAt = row.RevokedAt,
            Version = row.Version,
        });

    private byte[] Protect(Profile profile)
    {
        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(profile.Details);
        try
        {
            return protector.Protect(profile.Metadata.Owner, profile.Metadata.Id, plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}
