using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Brokers.Fixtures;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace PrivacyPipe.Brokers.Tests;

[TestClass]
public sealed class FixtureAdapterContractTests
{
    private static readonly DateTimeOffset Reviewed = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly RegistryProvenance Evidence = new(RegistrySourceKind.FictionalFixture,
        new Uri("https://registry.fixture.invalid/review"), Reviewed);

    private static BrokerSite Site(string key = "fixture", string version = "1.0", bool enabled = true) =>
        new(new("fixture-site"), new("fixture-org"), new Uri("https://broker.fixture.invalid"), Evidence,
            BrokerCapability.ReadOnlyDiscovery | BrokerCapability.RemovalRequest | BrokerCapability.DirectInquiry,
            key, version, new BrokerPolicyMetadata(new Uri("https://broker.fixture.invalid/policy"), 14, 2, true),
            [new BrokerChannel(BrokerChannelKind.ReadOnlyDiscovery,
                new Uri("https://broker.fixture.invalid/discovery"), enabled, Evidence),
             new BrokerChannel(BrokerChannelKind.OptOutForm,
                 new Uri("https://broker.fixture.invalid/optout"), enabled, Evidence),
             new BrokerChannel(BrokerChannelKind.PrivacyInquiry,
                 new Uri("https://broker.fixture.invalid/inquiry"), enabled, Evidence)]);

    [TestMethod]
    public async Task TypedObservationsAndNoRecordAreDistinguishedFromFailures()
    {
        var site = Site();
        var candidateQuery = new FixtureDiscoveryQuery(ProfileId.New(), site.Id);
        var emptyQuery = new FixtureDiscoveryQuery(ProfileId.New(), site.Id);
        var restrictedQuery = new FixtureDiscoveryQuery(ProfileId.New(), site.Id);
        var record = new ObservedRecord(Guid.NewGuid(), new ObservedIdentity("Synthetic Candidate"), Reviewed, Reviewed);
        var adapter = new FixtureBrokerAdapter(new Dictionary<FixtureDiscoveryQuery, AdapterResult<DiscoveryBatch>>
        {
            [candidateQuery] = AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates([record])),
            [emptyQuery] = AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.NoRecord()),
            [restrictedQuery] = AdapterResult<DiscoveryBatch>.HumanActionRequired(),
        });

        var found = await adapter.ObserveAsync(site, candidateQuery, CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(found);
        Assert.AreEqual(AdapterStatus.Succeeded, found.Status);
        Assert.AreEqual(record.Id, found.Value!.Observations.Single().Id);
        Assert.DoesNotContain("Synthetic Candidate", found.Value.ToString());
        var empty = await adapter.ObserveAsync(site, emptyQuery, CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(empty);
        Assert.AreEqual(DiscoveryOutcome.NoRecord, empty.Value!.Outcome);
        var unavailable = await adapter.ObserveAsync(site, new FixtureDiscoveryQuery(ProfileId.New(), site.Id), CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(unavailable);
        Assert.AreEqual(AdapterFailure.MissingFixture, unavailable.Failure);
        Assert.IsNull(unavailable.Value);
        var restricted = await adapter.ObserveAsync(site, restrictedQuery, CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(restricted);
        Assert.AreEqual(AdapterStatus.HumanActionRequired, restricted.Status);
        Assert.IsNull(restricted.Value);
    }

    [TestMethod]
    public async Task PlanningIsMetadataOnlyAndDisabledChannelsAreUnsupported()
    {
        var site = Site();
        var profile = ProfileId.New();
        var adapter = new FixtureBrokerAdapter([]);
        var candidate = Guid.NewGuid();
        var plan = await adapter.PlanAsync(site, new RequestPlanQuery(profile, site.Id, RequestPlanPurpose.MatchedRemoval,
            candidate), CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(plan);
        Assert.AreEqual(BrokerChannelKind.OptOutForm, plan.Value!.Channel);
        Assert.AreEqual(candidate, plan.Value.CandidateId);
        var inquiry = await adapter.PlanAsync(site, new RequestPlanQuery(profile, site.Id, RequestPlanPurpose.DirectInquiry,
            null), CancellationToken.None);
        Assert.AreEqual(BrokerChannelKind.PrivacyInquiry, inquiry.Value!.Channel);
        var unsupported = await adapter.PlanAsync(Site(enabled: false),
            new RequestPlanQuery(profile, site.Id, RequestPlanPurpose.MatchedRemoval, candidate), CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(unsupported);
        Assert.AreEqual(AdapterStatus.Unsupported, unsupported.Status);
        Assert.IsNull(unsupported.Value);
    }

    [TestMethod]
    public async Task RegistryResolutionIsExactAndCancellationIsObserved()
    {
        var site = Site();
        var adapter = new FixtureBrokerAdapter([]);
        var alternate = new AlternateFixture();
        var catalog = new AdapterCatalog([adapter, alternate]);
        Assert.AreSame(adapter, catalog.Resolve(site).Value);
        Assert.AreSame(alternate, catalog.Resolve(Site("alternate", "2.0")).Value);
        Assert.AreEqual(AdapterFailure.UnknownAdapterVersion, catalog.Resolve(Site(version: "1.1")).Failure);
        Assert.ThrowsExactly<ArgumentException>(() => new AdapterCatalog([adapter, adapter]));
        var unverifiedForFixture = new BrokerSite(site.Id, site.OrganizationId, site.Homepage,
            new RegistryProvenance(RegistrySourceKind.OfficialPublication,
                new Uri("https://registry.fixture.invalid/synthetic-official"), Reviewed),
            site.Capabilities, site.AdapterKey, site.AdapterVersion, site.Policy, site.Channels);
        Assert.AreEqual(AdapterFailure.UnreviewedChannel, catalog.Resolve(unverifiedForFixture).Failure);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() =>
            adapter.ObserveAsync(site, new FixtureDiscoveryQuery(ProfileId.New(), site.Id), cancellation.Token));
    }

    [TestMethod]
    public void ObservationContractRejectsDuplicatesInvalidTimesAndEmptyCandidates()
    {
        Assert.ThrowsExactly<ArgumentException>(() => DiscoveryBatch.Candidates([]));
        var record = new ObservedRecord(Guid.NewGuid(), new ObservedIdentity("Synthetic"), Reviewed, Reviewed);
        Assert.ThrowsExactly<ArgumentException>(() => DiscoveryBatch.Candidates([record, record]));
        Assert.ThrowsExactly<ArgumentException>(() =>
            new ObservedRecord(Guid.NewGuid(), record.Identity, Reviewed, Reviewed.AddDays(1)));
    }

    private sealed class AlternateFixture : IFixtureBrokerAdapter
    {
        public AdapterDescriptor Descriptor { get; } = new("alternate", "2.0", BrokerCapability.None);

        public Task<AdapterResult<DiscoveryBatch>> ObserveAsync(BrokerSite site, FixtureDiscoveryQuery query, CancellationToken ct) =>
            Task.FromResult(AdapterResult<DiscoveryBatch>.Unsupported(AdapterFailure.UnsupportedCapability));

        public Task<AdapterResult<RequestPlan>> PlanAsync(BrokerSite site, RequestPlanQuery query, CancellationToken ct) =>
            Task.FromResult(AdapterResult<RequestPlan>.Unsupported(AdapterFailure.UnsupportedCapability));
    }
}
