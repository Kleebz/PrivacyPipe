using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Profiles;

public sealed class ProfileConflictException() : Exception("The profile changed. Reload before editing.");

/// <summary>
/// Single-operator profile management. External work must use GetForUseAsync with an explicit scope.
/// </summary>
public sealed class ProfileService(IProfileRepository repository, TimeProvider clock)
{
    public async Task<ProfileMetadata> CreateAsync(OperatorId owner, AuthorizationKind kind, ProfileScope scope,
        bool authorizationConfirmed, ProfileDetails details, CancellationToken cancellationToken = default)
    {
        ValidateOwner(owner);
        ArgumentNullException.ThrowIfNull(details);
        var metadata = ProfileMetadata.Authorize(ProfileId.New(), owner, kind, scope, authorizationConfirmed,
            clock.GetUtcNow(), Guid.NewGuid());
        await repository.AddAsync(new Profile(metadata, details), cancellationToken);
        return metadata;
    }

    public Task<ProfileMetadata?> GetMetadataAsync(OperatorId owner, ProfileId id, CancellationToken cancellationToken = default)
    {
        ValidateIds(owner, id);
        return repository.FindMetadataAsync(owner, id, cancellationToken);
    }

    public Task<IReadOnlyList<ProfileMetadata>> ListAsync(OperatorId owner, int offset = 0, int limit = 50,
        CancellationToken cancellationToken = default)
    {
        ValidateOwner(owner);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 100);
        return repository.ListAsync(owner, offset, limit, cancellationToken);
    }

    // The authenticated owner may inspect active profile details, regardless of external action scope.
    public Task<Profile?> GetAsync(OperatorId owner, ProfileId id, CancellationToken cancellationToken = default)
    {
        ValidateIds(owner, id);
        return repository.FindActiveAsync(owner, id, ProfileScope.None, cancellationToken);
    }

    public Task<Profile?> GetForUseAsync(OperatorId owner, ProfileId id, ProfileScope requiredScope,
        CancellationToken cancellationToken = default)
    {
        ValidateIds(owner, id);
        ProfileMetadata.ValidateScope(requiredScope);
        return repository.FindActiveAsync(owner, id, requiredScope, cancellationToken);
    }

    public async Task<ProfileMetadata?> ReplaceDetailsAsync(OperatorId owner, ProfileId id, Guid expectedVersion,
        ProfileDetails details, CancellationToken cancellationToken = default)
    {
        ValidateIds(owner, id);
        ArgumentNullException.ThrowIfNull(details);
        if (expectedVersion == Guid.Empty)
        {
            throw new ArgumentException("Profile version is required.");
        }

        var metadata = await repository.FindMetadataAsync(owner, id, cancellationToken);
        if (metadata is null || metadata.Status == AuthorizationStatus.Revoked)
        {
            return null;
        }

        if (metadata.Version != expectedVersion)
        {
            throw new ProfileConflictException();
        }

        var updated = metadata.Edit(clock.GetUtcNow(), Guid.NewGuid());
        if (!await repository.ReplaceAsync(new Profile(updated, details), expectedVersion, cancellationToken))
        {
            throw new ProfileConflictException();
        }

        return updated;
    }

    // Logical deletion revokes authorization immediately; later retention/purge work is separate.
    public async Task<ProfileMetadata?> RevokeAsync(OperatorId owner, ProfileId id, CancellationToken cancellationToken = default)
    {
        ValidateIds(owner, id);
        await repository.RevokeAsync(owner, id, clock.GetUtcNow(), Guid.NewGuid(), cancellationToken);
        return await repository.FindMetadataAsync(owner, id, cancellationToken);
    }

    private static void ValidateOwner(OperatorId owner)
    {
        if (owner.IsEmpty)
        {
            throw new ArgumentException("Operator identifier is required.");
        }
    }

    private static void ValidateIds(OperatorId owner, ProfileId id)
    {
        ValidateOwner(owner);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Profile identifier is required.");
        }
    }
}
