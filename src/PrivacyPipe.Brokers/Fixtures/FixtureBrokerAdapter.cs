using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Domain.Brokers;

namespace PrivacyPipe.Brokers.Fixtures;

/// <summary>Deterministic offline adapter for explicitly keyed, synthetic scenarios.</summary>
public sealed class FixtureBrokerAdapter : IFixtureBrokerAdapter
{
    private readonly IReadOnlyDictionary<FixtureDiscoveryQuery, AdapterResult<DiscoveryBatch>> fixtures;

    public FixtureBrokerAdapter(IEnumerable<KeyValuePair<FixtureDiscoveryQuery, AdapterResult<DiscoveryBatch>>> fixtures)
    {
        ArgumentNullException.ThrowIfNull(fixtures);
        this.fixtures = fixtures.ToDictionary();
    }

    public AdapterDescriptor Descriptor { get; } = new("fixture", "1.0",
        BrokerCapability.ReadOnlyDiscovery | BrokerCapability.RemovalRequest | BrokerCapability.DirectInquiry);

    public Task<AdapterResult<DiscoveryBatch>> ObserveAsync(BrokerSite site, FixtureDiscoveryQuery query,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (query.ProfileId.IsEmpty || query.SiteId != site.Id || !IsConfiguredFixture(site))
        {
            return Task.FromResult(AdapterResult<DiscoveryBatch>.Unsupported(AdapterFailure.UnreviewedChannel));
        }

        if (!Allows(site, BrokerCapability.ReadOnlyDiscovery, BrokerChannelKind.ReadOnlyDiscovery))
        {
            return Task.FromResult(AdapterResult<DiscoveryBatch>.Unsupported(AdapterFailure.UnsupportedCapability));
        }

        return Task.FromResult(fixtures.TryGetValue(query, out var result) ? result :
            AdapterResult<DiscoveryBatch>.PermanentFailure(AdapterFailure.MissingFixture));
    }

    public Task<AdapterResult<RequestPlan>> PlanAsync(BrokerSite site, RequestPlanQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (query.ProfileId.IsEmpty || query.SiteId != site.Id || !IsConfiguredFixture(site))
        {
            return Task.FromResult(AdapterResult<RequestPlan>.Unsupported(AdapterFailure.UnreviewedChannel));
        }

        BrokerChannelKind channel;
        if (query.Purpose == RequestPlanPurpose.MatchedRemoval && query.CandidateId is { } id && id != Guid.Empty)
        {
            channel = Allows(site, BrokerCapability.RemovalRequest, BrokerChannelKind.OptOutForm)
                ? BrokerChannelKind.OptOutForm : BrokerChannelKind.OptOutEmail;
            if (!Allows(site, BrokerCapability.RemovalRequest, channel))
            {
                return UnsupportedPlan();
            }
        }
        else if (query.Purpose == RequestPlanPurpose.DirectInquiry && query.CandidateId is null &&
            Allows(site, BrokerCapability.DirectInquiry, BrokerChannelKind.PrivacyInquiry))
        {
            channel = BrokerChannelKind.PrivacyInquiry;
        }
        else
        {
            return UnsupportedPlan();
        }

        return Task.FromResult(AdapterResult<RequestPlan>.Success(new RequestPlan(site.Id, query.Purpose,
            channel, query.CandidateId)));
    }

    private bool IsConfiguredFixture(BrokerSite site) =>
        site.RelationshipEvidence.Kind == RegistrySourceKind.FictionalFixture &&
        site.AdapterKey == Descriptor.Key && site.AdapterVersion == Descriptor.Version;

    private bool Allows(BrokerSite site, BrokerCapability capability, BrokerChannelKind channel) =>
        (site.Capabilities & capability) == capability && (Descriptor.Capabilities & capability) == capability &&
        site.Channels.Any(value => value.Kind == channel && value.Enabled);

    private static Task<AdapterResult<RequestPlan>> UnsupportedPlan() =>
        Task.FromResult(AdapterResult<RequestPlan>.Unsupported(AdapterFailure.UnsupportedCapability));
}
