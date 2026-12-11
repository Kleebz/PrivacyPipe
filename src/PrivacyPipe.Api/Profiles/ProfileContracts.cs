using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Api.Profiles;

public sealed class ProfileAddressRequest
{
    public string? City { get; init; }
    public string? CountryCode { get; init; }
    public string? Line1 { get; init; }
    public string? Region { get; init; }
    public string? PostalCode { get; init; }
    public DateOnly? ValidFrom { get; init; }
    public DateOnly? ValidTo { get; init; }

    internal ProfileAddress ToDomain() => new(City ?? "", CountryCode ?? "", Line1, Region, PostalCode, ValidFrom, ValidTo);
}

public sealed class ProfileDetailsRequest
{
    public string? FullName { get; init; }
    public string[]? Aliases { get; init; }
    public ProfileAddressRequest?[]? Addresses { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }

    internal ProfileDetails ToDomain() => new(FullName ?? "", Aliases,
        Addresses?.Select(address => address?.ToDomain() ?? throw new ArgumentException("Address entry is required.")).ToArray(),
        Email, Phone);
}

public sealed class CreateProfileRequest
{
    public AuthorizationKind Kind { get; init; }
    public ProfileScope Scope { get; init; }
    public bool AuthorizationConfirmed { get; init; }
    public ProfileDetailsRequest? Details { get; init; }
}

public sealed class ReplaceProfileRequest
{
    public Guid Version { get; init; }
    public ProfileDetailsRequest? Details { get; init; }
}

public sealed record ProfileMetadataResponse(Guid Id, AuthorizationKind Kind, ProfileScope Scope,
    AuthorizationStatus Status, DateTimeOffset AuthorizedAt, DateTimeOffset UpdatedAt, DateTimeOffset? RevokedAt, Guid Version)
{
    internal static ProfileMetadataResponse From(ProfileMetadata value) => new(value.Id.Value, value.Kind, value.Scope,
        value.Status, value.AuthorizedAt, value.UpdatedAt, value.RevokedAt, value.Version);
}

public sealed class ProfileResponse(ProfileMetadataResponse metadata, ProfileDetails details)
{
    public ProfileMetadataResponse Metadata { get; } = metadata;
    public ProfileDetails Details { get; } = details;
}

public sealed record ApiStatus(string Product, bool DryRun, bool OutboundEnabled);
