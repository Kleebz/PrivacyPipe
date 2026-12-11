namespace PrivacyPipe.Domain.Profiles;

/// <summary>
/// Authorization metadata contains only opaque identifiers and lifecycle state.
/// </summary>
public sealed record ProfileMetadata
{
    public ProfileMetadata(ProfileId id, OperatorId owner, AuthorizationKind kind, ProfileScope scope,
        DateTimeOffset authorizedAt, DateTimeOffset updatedAt, DateTimeOffset? revokedAt, Guid version)
    {
        if (id.IsEmpty || owner.IsEmpty || version == Guid.Empty)
        {
            throw new ArgumentException("Opaque identifiers and version are required.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentException("Invalid authorization kind.");
        }

        ValidateScope(scope);
        if (updatedAt < authorizedAt || revokedAt < authorizedAt || revokedAt > updatedAt)
        {
            throw new ArgumentException("Invalid profile lifecycle dates.");
        }

        Id = id;
        Owner = owner;
        Kind = kind;
        Scope = scope;
        AuthorizedAt = authorizedAt.ToUniversalTime();
        UpdatedAt = updatedAt.ToUniversalTime();
        RevokedAt = revokedAt?.ToUniversalTime();
        Version = version;
    }

    public ProfileId Id { get; }
    public OperatorId Owner { get; }
    public AuthorizationKind Kind { get; }
    public ProfileScope Scope { get; }
    public DateTimeOffset AuthorizedAt { get; }
    public DateTimeOffset UpdatedAt { get; }
    public DateTimeOffset? RevokedAt { get; }
    public Guid Version { get; }
    public AuthorizationStatus Status => RevokedAt.HasValue ? AuthorizationStatus.Revoked : AuthorizationStatus.Active;

    public static ProfileMetadata Authorize(ProfileId id, OperatorId owner, AuthorizationKind kind,
        ProfileScope scope, bool confirmed, DateTimeOffset now, Guid version)
    {
        if (!confirmed)
        {
            throw new ArgumentException("Explicit authorization confirmation is required.");
        }

        return new(id, owner, kind, scope, now, now, null, version);
    }

    public bool Allows(ProfileScope requested)
    {
        ValidateScope(requested);
        return Status == AuthorizationStatus.Active && (Scope & requested) == requested;
    }

    public ProfileMetadata Edit(DateTimeOffset now, Guid version)
    {
        if (Status != AuthorizationStatus.Active)
        {
            throw new InvalidOperationException("A revoked profile cannot be edited.");
        }

        return new(Id, Owner, Kind, Scope, AuthorizedAt, now < UpdatedAt ? UpdatedAt : now, null, version);
    }

    public static void ValidateScope(ProfileScope scope)
    {
        const ProfileScope supported = ProfileScope.Discovery | ProfileScope.Removal | ProfileScope.Monitoring;
        if (scope == ProfileScope.None || (scope & ~supported) != 0)
        {
            throw new ArgumentException("An explicit supported authorization scope is required.");
        }
    }
}

/// <summary>
/// A profile's identifying fields, obtainable only through owner-scoped use cases.
/// </summary>
public sealed class Profile
{
    public Profile(ProfileMetadata metadata, ProfileDetails details)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(details);
        if (metadata.Status != AuthorizationStatus.Active)
        {
            throw new InvalidOperationException("Revoked profiles cannot expose identifying fields.");
        }

        Metadata = metadata;
        Details = details;
    }

    public ProfileMetadata Metadata { get; }
    public ProfileDetails Details { get; }
}
