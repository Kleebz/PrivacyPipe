using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Domain.Brokers;

namespace PrivacyPipe.Brokers.PilotFixtures;

/// <summary>Fictional form requires human review. No browser, execution, or challenge bypass.</summary>
public sealed class ManualFormFixtureAdapter(PilotFixtureRegistry registry, IEnumerable<PilotFixtureCapture> captures)
    : IFixtureBrokerAdapter
{
    private readonly PilotFixtureGuard guard = new(registry.ManualForm, captures);
    public AdapterDescriptor Descriptor => guard.Descriptor;

    public Task<AdapterResult<DiscoveryBatch>> ObserveAsync(BrokerSite site, FixtureDiscoveryQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(guard.Observe(site, query));
    }

    public Task<AdapterResult<RequestPlan>> PlanAsync(BrokerSite site, RequestPlanQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = guard.MatchedPlan(site, query, BrokerChannelKind.OptOutForm);
        return Task.FromResult(result.Status == AdapterStatus.Succeeded
            ? AdapterResult<RequestPlan>.HumanActionRequired(AdapterFailure.ManualReviewRequired)
            : result);
    }
}
