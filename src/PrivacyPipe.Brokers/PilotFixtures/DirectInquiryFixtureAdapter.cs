using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Domain.Brokers;

namespace PrivacyPipe.Brokers.PilotFixtures;

/// <summary>No listing capability. A direct inquiry preview is distinct from a matched-record removal.</summary>
public sealed class DirectInquiryFixtureAdapter(PilotFixtureRegistry registry) : IFixtureBrokerAdapter
{
    private readonly PilotFixtureGuard guard = new(registry.DirectInquiry, []);
    public AdapterDescriptor Descriptor => guard.Descriptor;

    public Task<AdapterResult<DiscoveryBatch>> ObserveAsync(BrokerSite site, FixtureDiscoveryQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var reason = guard.Validate(site, query.ProfileId, query.SiteId);
        return Task.FromResult(reason == AdapterFailure.None
            ? AdapterResult<DiscoveryBatch>.Unsupported(AdapterFailure.UnsupportedCapability)
            : PilotFixtureGuard.Rejected<DiscoveryBatch>(reason));
    }

    public Task<AdapterResult<RequestPlan>> PlanAsync(BrokerSite site, RequestPlanQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var reason = guard.Validate(site, query.ProfileId, query.SiteId);
        if (reason != AdapterFailure.None) return Task.FromResult(PilotFixtureGuard.Rejected<RequestPlan>(reason));
        return Task.FromResult(query.Purpose == RequestPlanPurpose.DirectInquiry && query.CandidateId is null
            ? AdapterResult<RequestPlan>.Success(new(site.Id, query.Purpose, BrokerChannelKind.PrivacyInquiry, null))
            : AdapterResult<RequestPlan>.Unsupported(AdapterFailure.UnsupportedCapability));
    }
}
