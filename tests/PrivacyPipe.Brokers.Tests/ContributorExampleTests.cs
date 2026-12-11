using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Brokers.Tests;

/// <summary>Runnable test-only example for contributors; deliberately never registered in an application host.</summary>
[TestClass]
public sealed class ContributorExampleTests
{
    private static readonly DateTimeOffset ReviewedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly RegistryProvenance Provenance = new(RegistrySourceKind.FictionalFixture,
        new Uri("https://contributor.fixture.invalid/procedure-v1"), ReviewedAt);

    private static BrokerSite Site(string version = "1.0", bool enabled = true) =>
        new(new("contributor-listing"), new("contributor-org"), new Uri("https://contributor.fixture.invalid"),
            Provenance, BrokerCapability.ReadOnlyDiscovery, "contributor-listing", version,
            new BrokerPolicyMetadata(Provenance.Source, 14, 2, true),
            [new BrokerChannel(BrokerChannelKind.ReadOnlyDiscovery,
                new Uri("https://contributor.fixture.invalid/listing"), enabled, Provenance)]);

    [TestMethod]
    public async Task ExplicitCapturesDistinguishCandidatesAbsenceAndMissingData()
    {
        var site = Site();
        var found = ProfileId.New();
        var absent = ProfileId.New();
        var observation = new ObservedRecord(Guid.NewGuid(), new ObservedIdentity("Synthetic Contributor Example"),
            ReviewedAt, ReviewedAt);
        var adapter = new ExampleListingAdapter(site, new Dictionary<ProfileId, AdapterResult<DiscoveryBatch>>
        {
            [found] = AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates([observation])),
            [absent] = AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.NoRecord()),
        });
        var catalog = new AdapterCatalog([adapter]);
        Assert.AreSame(adapter, catalog.Resolve(site).Value);
        var result = await adapter.ObserveAsync(site, new(found, site.Id), CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(result);
        Assert.AreEqual(observation.Id, result.Value!.Observations.Single().Id);
        var noRecord = await adapter.ObserveAsync(site, new(absent, site.Id), CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(noRecord);
        Assert.AreEqual(DiscoveryOutcome.NoRecord, noRecord.Value!.Outcome);
        var missing = await adapter.ObserveAsync(site, new(ProfileId.New(), site.Id), CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(missing);
        Assert.AreEqual(AdapterFailure.MissingFixture, missing.Failure);
        Assert.IsNull(missing.Value);
    }

    [TestMethod]
    public async Task ChangedProcedureRestrictedCaptureAndUnsupportedPlanFailClosed()
    {
        var site = Site();
        var profile = ProfileId.New();
        var adapter = new ExampleListingAdapter(site, new Dictionary<ProfileId, AdapterResult<DiscoveryBatch>>
        {
            [profile] = AdapterResult<DiscoveryBatch>.HumanActionRequired(),
        });
        var query = new FixtureDiscoveryQuery(profile, site.Id);
        Assert.AreEqual(AdapterFailure.UnknownAdapterVersion, new AdapterCatalog([adapter]).Resolve(Site("2.0")).Failure);
        var changed = await adapter.ObserveAsync(Site(enabled: false), query, CancellationToken.None);
        Assert.AreEqual(AdapterFailure.ChangedProcedure, changed.Failure);
        Assert.IsNull(changed.Value);
        var restricted = await adapter.ObserveAsync(site, query, CancellationToken.None);
        Assert.AreEqual(AdapterStatus.HumanActionRequired, restricted.Status);
        Assert.IsNull(restricted.Value);
        var wrongSite = await adapter.ObserveAsync(site, query with { SiteId = new("unregistered") }, CancellationToken.None);
        Assert.AreEqual(AdapterFailure.UnreviewedChannel, wrongSite.Failure);
        var plan = await adapter.PlanAsync(site, new(profile, site.Id, RequestPlanPurpose.MatchedRemoval, Guid.NewGuid()), CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(plan);
        Assert.AreEqual(AdapterFailure.UnsupportedCapability, plan.Failure);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => adapter.ObserveAsync(site, query, cancelled.Token));
    }

    // The minimal example: reviewed metadata and explicitly injected synthetic captures only.
    // No external I/O, identifying profile details, destination or execution primitive.
    private sealed class ExampleListingAdapter(BrokerSite reviewed,
        IReadOnlyDictionary<ProfileId, AdapterResult<DiscoveryBatch>> captures) : IFixtureBrokerAdapter
    {
        public AdapterDescriptor Descriptor { get; } = new("contributor-listing", "1.0", BrokerCapability.ReadOnlyDiscovery);

        public Task<AdapterResult<DiscoveryBatch>> ObserveAsync(BrokerSite site, FixtureDiscoveryQuery query, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (query.ProfileId.IsEmpty || site.Id != reviewed.Id || query.SiteId != site.Id ||
                site.RelationshipEvidence.Kind != RegistrySourceKind.FictionalFixture)
                return Task.FromResult(AdapterResult<DiscoveryBatch>.Unsupported(AdapterFailure.UnreviewedChannel));
            if (site.OrganizationId != reviewed.OrganizationId || site.Homepage != reviewed.Homepage ||
                site.AdapterKey != Descriptor.Key || site.AdapterVersion != Descriptor.Version ||
                site.Capabilities != Descriptor.Capabilities || site.Policy != reviewed.Policy || !site.Policy.Reviewed ||
                site.RelationshipEvidence != reviewed.RelationshipEvidence || !site.Channels.SequenceEqual(reviewed.Channels) ||
                !site.Channels.Any(channel => channel.Enabled && channel.Kind == BrokerChannelKind.ReadOnlyDiscovery))
                return Task.FromResult(AdapterResult<DiscoveryBatch>.HumanActionRequired(AdapterFailure.ChangedProcedure));
            return Task.FromResult(captures.TryGetValue(query.ProfileId, out var capture)
                ? capture : AdapterResult<DiscoveryBatch>.PermanentFailure(AdapterFailure.MissingFixture));
        }

        public Task<AdapterResult<RequestPlan>> PlanAsync(BrokerSite site, RequestPlanQuery query, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(AdapterResult<RequestPlan>.Unsupported(AdapterFailure.UnsupportedCapability));
        }
    }
}
