using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Brokers;

public enum PreviewStatus { ReadyForDryRunReview = 1, HumanReviewRequired, ProfileDenied }
public sealed record PlanPreview(PreviewStatus Status, AdapterFailure Reason, RequestPlan? Plan = null, string? SyntheticText = null);

/// <summary>Owner-scoped preview of fixture metadata only. A plan is not authorization to create or submit an action.</summary>
public sealed class FixturePlanPreviewService(BrokerRegistryService registry, ProfileService profiles, AdapterCatalog adapters)
{
    public async Task<PlanPreview> PreviewAsync(OperatorId owner, RequestPlanQuery query, CancellationToken ct)
    {
        var scope = query.Purpose == RequestPlanPurpose.MatchedRemoval ? ProfileScope.Discovery | ProfileScope.Removal : ProfileScope.Removal;
        var profile = await profiles.GetMetadataAsync(owner, query.ProfileId, ct);
        if (profile?.Allows(scope) != true) return new(PreviewStatus.ProfileDenied, AdapterFailure.None);
        if (!Enum.IsDefined(query.Purpose) ||
            (query.Purpose == RequestPlanPurpose.MatchedRemoval ? !query.CandidateId.HasValue || query.CandidateId.Value == Guid.Empty : query.CandidateId is not null))
            return Review(AdapterFailure.InvalidObservation);

        var site = await registry.GetSiteAsync(query.SiteId, ct);
        if (site is null || site.RelationshipEvidence.Kind != RegistrySourceKind.FictionalFixture || !site.Policy.Reviewed)
            return Review(AdapterFailure.UnreviewedChannel);
        var resolved = adapters.Resolve(site);
        if (resolved.Value is not { } adapter) return Review(resolved.Failure);

        AdapterResult<RequestPlan> result;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            result = await adapter.PlanAsync(site, query, timeout.Token).WaitAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Review(AdapterFailure.Unavailable);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return Review(AdapterFailure.InvalidObservation);
        }

        var current = await profiles.GetMetadataAsync(owner, query.ProfileId, ct);
        if (current?.Allows(scope) != true || current.Version != profile.Version)
            return new(PreviewStatus.ProfileDenied, AdapterFailure.None);
        if (result is null) return Review(AdapterFailure.InvalidObservation);
        if (result.Value is not { } plan || result.Status != AdapterStatus.Succeeded)
            return Review(result.Failure);
        var capability = query.Purpose == RequestPlanPurpose.DirectInquiry ? BrokerCapability.DirectInquiry : BrokerCapability.RemovalRequest;
        if (plan.SiteId != site.Id || plan.Purpose != query.Purpose || plan.CandidateId != query.CandidateId ||
            (site.Capabilities & capability) == 0 || (adapter.Descriptor.Capabilities & capability) == 0 ||
            (query.Purpose == RequestPlanPurpose.DirectInquiry ? plan.Channel != BrokerChannelKind.PrivacyInquiry :
                plan.Channel is not (BrokerChannelKind.OptOutEmail or BrokerChannelKind.OptOutForm)) ||
            site.Channels.Count(channel => channel.Kind == plan.Channel && channel.Enabled &&
                channel.Evidence?.Kind == RegistrySourceKind.FictionalFixture) != 1)
            return Review(AdapterFailure.UnreviewedChannel);

        string text = query.Purpose == RequestPlanPurpose.DirectInquiry
            ? "Synthetic preview only. Simulate an inquiry about whether a record exists. No personal data or attachments."
            : "Synthetic preview only. Simulate the standard removal request for the selected fixture record. No personal data or attachments.";
        return new(PreviewStatus.ReadyForDryRunReview, AdapterFailure.None, plan, text);
    }

    private static PlanPreview Review(AdapterFailure reason) => new(PreviewStatus.HumanReviewRequired, reason);
}
