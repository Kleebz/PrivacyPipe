using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Profiles;

public interface IProfileRepository
{
    Task AddAsync(Profile profile, CancellationToken cancellationToken);
    Task<ProfileMetadata?> FindMetadataAsync(OperatorId owner, ProfileId id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProfileMetadata>> ListAsync(OperatorId owner, int offset, int limit, CancellationToken cancellationToken);
    Task<Profile?> FindActiveAsync(OperatorId owner, ProfileId id, ProfileScope requiredScope, CancellationToken cancellationToken);
    Task<bool> ReplaceAsync(Profile profile, Guid expectedVersion, CancellationToken cancellationToken);
    Task RevokeAsync(OperatorId owner, ProfileId id, DateTimeOffset now, Guid newVersion, CancellationToken cancellationToken);
}
