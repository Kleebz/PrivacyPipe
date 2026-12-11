using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Domain.Brokers;

namespace PrivacyPipe.Brokers.PilotFixtures;

/// <summary>Listing-backed fixture; only known synthetic candidates can produce email planning metadata.</summary>
public sealed class DirectoryEmailFixtureAdapter(PilotFixtureRegistry registry, IEnumerable<PilotFixtureCapture> captures)
    : IFixtureBrokerAdapter
{
    private readonly PilotFixtureGuard guard = new(registry.DirectoryEmail, captures);
    public AdapterDescriptor Descriptor => guard.Descriptor;

    public Task<AdapterResult<DiscoveryBatch>> ObserveAsync(BrokerSite site, FixtureDiscoveryQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(guard.Observe(site, query));
    }

    public Task<AdapterResult<RequestPlan>> PlanAsync(BrokerSite site, RequestPlanQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(guard.MatchedPlan(site, query, BrokerChannelKind.OptOutEmail));
    }
}
