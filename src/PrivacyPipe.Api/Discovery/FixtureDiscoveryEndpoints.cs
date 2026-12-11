using System.Security.Claims;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Brokers.PilotFixtures;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Policy;

namespace PrivacyPipe.Api.Discovery;

public sealed record FixtureDiscoveryRequest(Guid ProfileId, string Site, Guid RequestId, bool Confirmed);

internal static class FixtureDiscoveryEndpoints
{
    internal static void MapFixtureDiscovery(this WebApplication app)
    {
        app.MapPost("/api/discovery/fixture", RunAsync).RequireAuthorization("OperatorOnly");
    }

    private static async Task<IResult> RunAsync(FixtureDiscoveryRequest request, ClaimsPrincipal user,
        BrokerRegistryRepository repository, ProfileService profiles, DiscoveryRepository discovery,
        LocalPolicyJournal policy, TimeProvider clock, CancellationToken ct)
    {
        if (!request.Confirmed || request.ProfileId == Guid.Empty || request.RequestId == Guid.Empty)
            return Results.BadRequest();
        RegistryValidation.Slug(request.Site);
        var owner = new OperatorId(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!));
        var profile = new ProfileId(request.ProfileId);
        if (await profiles.GetMetadataAsync(owner, profile, ct) is not { } metadata || !metadata.Allows(ProfileScope.Discovery))
            return Results.NotFound();
        var registry = new BrokerRegistryService(repository, clock);
        var site = await registry.GetSiteAsync(new(request.Site), ct);
        if (site is null || site.RelationshipEvidence.Kind != RegistrySourceKind.FictionalFixture || !site.Policy.Reviewed)
            return Results.NotFound();
        if (await policy.IsPausedAsync(site.OrganizationId, ct)) return Results.Conflict();
        // Do not manufacture a capture from operator identity data. The installed fictional adapters
        // report MissingFixture when no explicitly supplied synthetic capture exists.
        var expected = new PilotFixtureRegistry(site.RelationshipEvidence.ReviewedAt);
        if (site.Id != expected.DirectoryEmail.Id && site.Id != expected.ManualForm.Id) return Results.NotFound();
        var catalog = new AdapterCatalog([new DirectoryEmailFixtureAdapter(expected, []), new ManualFormFixtureAdapter(expected, [])]);
        using var pipeline = new DiscoveryPipeline(registry, profiles, catalog, discovery, clock);
        var result = (await pipeline.RunBatchAsync(owner, profile, [new(request.RequestId, site.Id)], ct)).Single();
        return result.Status switch
        {
            DiscoveryRunStatus.ProfileDenied => Results.NotFound(),
            DiscoveryRunStatus.ProfileChanged => Results.Conflict(),
            _ => Results.Ok(result)
        };
    }
}
