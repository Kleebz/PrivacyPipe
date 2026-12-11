using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Evidence;

public interface IEvidenceReferenceStore
{
    Task<EvidenceId?> AddAsync(OperatorId owner, ProfileId profileId, EvidenceCategory category, string reference,
        CancellationToken cancellationToken = default);
    Task<EvidenceReference?> GetAsync(OperatorId owner, ProfileId profileId, EvidenceId id,
        CancellationToken cancellationToken = default);
}
