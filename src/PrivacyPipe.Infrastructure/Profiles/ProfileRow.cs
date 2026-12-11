using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Infrastructure.Profiles;

internal sealed class ProfileRow
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public AuthorizationKind Kind { get; set; }
    public ProfileScope Scope { get; set; }
    public DateTimeOffset AuthorizedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid Version { get; set; }
    public byte[] ProtectedPayload { get; set; } = [];

    public ProfileMetadata Metadata() => new(new ProfileId(Id), new OperatorId(OwnerId), Kind, Scope,
        AuthorizedAt, UpdatedAt, RevokedAt, Version);
}
