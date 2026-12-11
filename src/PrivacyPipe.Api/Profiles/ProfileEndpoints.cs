using System.Security.Claims;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Api.Profiles;

internal static class ProfileEndpoints
{
    internal static void MapProfileEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/profiles").RequireAuthorization("OperatorOnly");
        group.MapPost("", CreateAsync).Produces<ProfileMetadataResponse>(StatusCodes.Status201Created);
        group.MapGet("", ListAsync).Produces<ProfileMetadataResponse[]>();
        group.MapGet("/{id:guid}", GetAsync).Produces<ProfileResponse>().Produces(StatusCodes.Status404NotFound);
        group.MapPut("/{id:guid}", ReplaceAsync).Produces<ProfileMetadataResponse>()
            .Produces(StatusCodes.Status404NotFound).Produces(StatusCodes.Status409Conflict);
        group.MapDelete("/{id:guid}", RevokeAsync).Produces<ProfileMetadataResponse>().Produces(StatusCodes.Status404NotFound);
        group.MapGet("/{id:guid}/authorization", CheckAuthorizationAsync).Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> CreateAsync(CreateProfileRequest request, ClaimsPrincipal user, ProfileService service,
        CancellationToken ct)
    {
        var details = request.Details?.ToDomain() ?? throw new ArgumentException("Profile details are required.");
        var profile = await service.CreateAsync(Owner(user), request.Kind, request.Scope, request.AuthorizationConfirmed,
            details, ct);
        return Results.Created($"/api/profiles/{profile.Id.Value}", ProfileMetadataResponse.From(profile));
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal user, ProfileService service, int? offset, int? limit,
        CancellationToken ct)
    {
        var profiles = await service.ListAsync(Owner(user), offset ?? 0, limit ?? 50, ct);
        return Results.Ok(profiles.Select(ProfileMetadataResponse.From).ToArray());
    }

    private static async Task<IResult> GetAsync(Guid id, ClaimsPrincipal user, ProfileService service, CancellationToken ct)
    {
        var profile = await service.GetAsync(Owner(user), new ProfileId(id), ct);
        return profile is null ? Results.NotFound() :
            Results.Ok(new ProfileResponse(ProfileMetadataResponse.From(profile.Metadata), profile.Details));
    }

    private static async Task<IResult> ReplaceAsync(Guid id, ReplaceProfileRequest request, ClaimsPrincipal user,
        ProfileService service, CancellationToken ct)
    {
        var details = request.Details?.ToDomain() ?? throw new ArgumentException("Profile details are required.");
        var profile = await service.ReplaceDetailsAsync(Owner(user), new ProfileId(id), request.Version, details, ct);
        return profile is null ? Results.NotFound() : Results.Ok(ProfileMetadataResponse.From(profile));
    }

    private static async Task<IResult> RevokeAsync(Guid id, ClaimsPrincipal user, ProfileService service, CancellationToken ct)
    {
        var profile = await service.RevokeAsync(Owner(user), new ProfileId(id), ct);
        return profile is null ? Results.NotFound() : Results.Ok(ProfileMetadataResponse.From(profile));
    }

    private static async Task<IResult> CheckAuthorizationAsync(Guid id, ProfileScope scope, ClaimsPrincipal user,
        ProfileService service, CancellationToken ct)
    {
        ProfileMetadata.ValidateScope(scope);
        var profile = await service.GetMetadataAsync(Owner(user), new ProfileId(id), ct);
        if (profile is null)
        {
            return Results.NotFound();
        }

        return profile.Allows(scope) ? Results.NoContent() : Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    private static OperatorId Owner(ClaimsPrincipal user) =>
        new(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!));
}
