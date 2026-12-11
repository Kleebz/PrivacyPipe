using PrivacyPipe.Domain.Evidence;

namespace PrivacyPipe.Infrastructure.Evidence;

internal sealed class EvidenceRow
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public EvidenceCategory Category { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public byte[] ProtectedPayload { get; init; } = [];
}
