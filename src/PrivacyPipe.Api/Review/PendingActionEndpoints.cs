using System.Security.Claims;
using PrivacyPipe.Application.Evidence;
using PrivacyPipe.Application.Paperwork;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Paperwork;
using PrivacyPipe.Infrastructure.Review;

namespace PrivacyPipe.Api.Review;

internal static class PendingActionEndpoints
{
    internal static void MapPendingActionEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/pending-actions").RequireAuthorization("OperatorOnly");
        group.MapGet("", ListAsync).Produces<PendingActionNotice[]>();
        group.MapGet("/{id:guid}", FindAsync).Produces<PendingActionDetail>().Produces(404);
        group.MapGet("/{id:guid}/draft", DraftAsync).Produces<PaperworkDraft>().Produces(404);
        app.MapGet("/api/profiles/{profile:guid}/escalation", EscalationAsync).RequireAuthorization("OperatorOnly")
            .Produces<EscalationEvidenceDraft>().Produces(404);
        group.MapGet("/{id:guid}/evidence", EvidenceAsync).Produces<PrivacyPipe.Domain.Evidence.EvidenceReference>().Produces(404);
        group.MapPost("/{id:guid}/resolve", ResolveAsync).Produces<ReviewResolution>().Produces(404).Produces(409);
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal user, PendingActionStore store, int? offset, int? limit, CancellationToken ct) =>
        Results.Ok(await store.ListAsync(Owner(user), offset ?? 0, limit ?? 50, ct));

    private static async Task<IResult> FindAsync(Guid id, ClaimsPrincipal user, PendingActionStore store, CancellationToken ct) =>
        await store.FindAsync(Owner(user), id, ct) is { } detail ? Results.Ok(detail) : Results.NotFound();

    private static async Task<IResult> DraftAsync(Guid id, ClaimsPrincipal user, PaperworkService service, CancellationToken ct) =>
        await service.PreviewAsync(Owner(user), id, ct) is { } draft ? Results.Ok(draft) : Results.NotFound();

    private static async Task<IResult> EscalationAsync(Guid profile, string organization, ClaimsPrincipal user,
        PaperworkService service, CancellationToken ct)
    {
        RegistryValidation.Slug(organization);
        return await service.EscalationAsync(Owner(user), new(profile), new(organization), ct) is { } draft
            ? Results.Ok(draft) : Results.NotFound();
    }

    private static async Task<IResult> EvidenceAsync(Guid id, ClaimsPrincipal user, PendingActionStore store,
        IEvidenceReferenceStore evidence, CancellationToken ct) =>
        await store.GetEvidenceAsync(Owner(user), id, evidence, ct) is { } reference ? Results.Ok(reference) : Results.NotFound();

    private static async Task<IResult> ResolveAsync(Guid id, PendingActionResolution request, ClaimsPrincipal user,
        PendingActionStore store, CancellationToken ct)
    {
        var result = await store.ResolveAsync(Owner(user), id, request, ct);
        return result.Status switch
        {
            ReviewResolutionStatus.Recorded => Results.Ok(result),
            ReviewResolutionStatus.NotFound => Results.NotFound(),
            _ => Results.Conflict(result),
        };
    }

    private static OperatorId Owner(ClaimsPrincipal user) => new(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!));
}
