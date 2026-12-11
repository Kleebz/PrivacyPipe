using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Mail;
using PrivacyPipe.Application.Outbox;
using PrivacyPipe.Brokers.PilotFixtures;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Brokers.Tests;

[TestClass]
public sealed class PilotAdapterContractTests
{
    private static readonly DateTimeOffset Reviewed = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task ListingEmailUsesKnownCandidateAndProducesMinimalSyntheticPreview()
    {
        var metadata = new PilotFixtureRegistry(Reviewed);
        var profile = ProfileId.New();
        var observation = new ObservedRecord(Guid.NewGuid(), new ObservedIdentity("Synthetic Listing", "fixture@example.invalid"), Reviewed, Reviewed);
        var empty = ProfileId.New();
        var adapter = new DirectoryEmailFixtureAdapter(metadata,
            [new(profile, "1.0", AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates([observation]))),
             new(empty, "1.0", AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.NoRecord()))]);
        var site = metadata.DirectoryEmail;
        var discovery = await adapter.ObserveAsync(site, new(profile, site.Id), CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(discovery);
        Assert.AreEqual(observation.Id, discovery.Value!.Observations.Single().Id);
        var plan = await adapter.PlanAsync(site, new(profile, site.Id, RequestPlanPurpose.MatchedRemoval, observation.Id), CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(plan);
        Assert.AreEqual(BrokerChannelKind.OptOutEmail, plan.Value!.Channel);
        Assert.AreEqual(observation.Id, plan.Value.CandidateId);
        Assert.AreEqual(AdapterFailure.InvalidObservation, (await adapter.PlanAsync(site,
            new(profile, site.Id, RequestPlanPurpose.MatchedRemoval, Guid.NewGuid()), CancellationToken.None)).Failure);
        Assert.AreEqual(AdapterStatus.Unsupported, (await adapter.PlanAsync(site,
            new(profile, site.Id, RequestPlanPurpose.DirectInquiry, null), CancellationToken.None)).Status);
        Assert.AreEqual(DiscoveryOutcome.NoRecord, (await adapter.ObserveAsync(site,
            new(empty, site.Id), CancellationToken.None)).Value!.Outcome);
        Assert.AreEqual(AdapterFailure.InvalidObservation, (await adapter.PlanAsync(site,
            new(empty, site.Id, RequestPlanPurpose.MatchedRemoval, observation.Id), CancellationToken.None)).Failure);
        Assert.AreEqual(AdapterFailure.MissingFixture, (await adapter.ObserveAsync(site,
            new(ProfileId.New(), site.Id), CancellationToken.None)).Failure);
        var mail = FixtureMailRequest.Prepare(new ActionIntentId(Guid.NewGuid()), site);
        StringAssert.EndsWith(mail.Recipient, ".invalid");
        Assert.DoesNotContain("Synthetic Listing", mail.PlainText);
        Assert.DoesNotContain("fixture@example.invalid", mail.PlainText);
        StringAssert.Contains(mail.PlainText, "Synthetic test only");
    }

    [TestMethod]
    public async Task ChangedProcedureAndManualFormNeverProduceActionPlan()
    {
        var metadata = new PilotFixtureRegistry(Reviewed);
        var profile = ProfileId.New();
        var observation = new ObservedRecord(Guid.NewGuid(), new ObservedIdentity("Synthetic Form"), Reviewed, Reviewed);
        var capture = new PilotFixtureCapture(profile, "1.0", AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates([observation])));
        var form = new ManualFormFixtureAdapter(metadata, [capture]);
        var formSite = metadata.ManualForm;
        var query = new RequestPlanQuery(profile, formSite.Id, RequestPlanPurpose.MatchedRemoval, observation.Id);
        var manual = await form.PlanAsync(formSite, query, CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(manual);
        Assert.AreEqual(AdapterStatus.HumanActionRequired, manual.Status);
        Assert.AreEqual(AdapterFailure.ManualReviewRequired, manual.Failure);
        var changed = new ManualFormFixtureAdapter(metadata, [capture with { ProcedureRevision = "2.0" }]);
        Assert.AreEqual(AdapterFailure.ChangedProcedure, (await changed.ObserveAsync(formSite, new(profile, formSite.Id), CancellationToken.None)).Failure);
        Assert.AreEqual(AdapterFailure.ChangedProcedure, (await changed.PlanAsync(formSite, query, CancellationToken.None)).Failure);
        var restricted = new ManualFormFixtureAdapter(metadata, [capture with { Observation = AdapterResult<DiscoveryBatch>.HumanActionRequired() }]);
        Assert.AreEqual(AdapterFailure.AccessRestricted, (await restricted.PlanAsync(formSite, query, CancellationToken.None)).Failure);

        var changedSite = new BrokerSite(formSite.Id, formSite.OrganizationId, formSite.Homepage, formSite.RelationshipEvidence,
            formSite.Capabilities, formSite.AdapterKey, formSite.AdapterVersion, new(formSite.Policy.Source, 30, 0, true), formSite.Channels);
        Assert.AreEqual(AdapterFailure.ChangedProcedure, (await form.PlanAsync(changedSite, query, CancellationToken.None)).Failure);
        var wrongSite = metadata.DirectoryEmail;
        Assert.AreEqual(AdapterFailure.UnreviewedChannel, (await form.PlanAsync(wrongSite,
            query with { SiteId = wrongSite.Id }, CancellationToken.None)).Failure);
    }

    [TestMethod]
    public async Task InquiryOnlyDoesNotInventListingOrRemovalCapability()
    {
        var metadata = new PilotFixtureRegistry(Reviewed);
        var site = metadata.DirectInquiry;
        var profile = ProfileId.New();
        var adapter = new DirectInquiryFixtureAdapter(metadata);
        var unsupported = await adapter.ObserveAsync(site, new(profile, site.Id), CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(unsupported);
        Assert.AreEqual(AdapterStatus.Unsupported, unsupported.Status);
        var result = await adapter.PlanAsync(site, new(profile, site.Id, RequestPlanPurpose.DirectInquiry, null), CancellationToken.None);
        AdapterContractAssertions.HasConsistentResult(result);
        Assert.AreEqual(BrokerChannelKind.PrivacyInquiry, result.Value!.Channel);
        Assert.IsNull(result.Value.CandidateId);
        Assert.AreEqual(AdapterStatus.Unsupported, (await adapter.PlanAsync(site,
            new(profile, site.Id, RequestPlanPurpose.DirectInquiry, Guid.NewGuid()), CancellationToken.None)).Status);
        Assert.AreEqual(AdapterStatus.Unsupported, (await adapter.PlanAsync(site,
            new(profile, site.Id, RequestPlanPurpose.MatchedRemoval, Guid.NewGuid()), CancellationToken.None)).Status);

        var catalog = new AdapterCatalog([new DirectoryEmailFixtureAdapter(metadata, []), new ManualFormFixtureAdapter(metadata, []), adapter]);
        foreach (var item in metadata.Import().Sites)
        {
            Assert.AreEqual(RegistrySourceKind.FictionalFixture, item.RelationshipEvidence.Kind);
            Assert.IsTrue(item.Policy.Reviewed);
            Assert.IsTrue(item.Homepage.Host.EndsWith(".invalid", StringComparison.Ordinal));
            Assert.AreEqual(item.Capabilities, catalog.Resolve(item).Value!.Descriptor.Capabilities);
        }
        var changedVersion = new BrokerSite(site.Id, site.OrganizationId, site.Homepage, site.RelationshipEvidence,
            site.Capabilities, site.AdapterKey, "2.0", site.Policy, site.Channels);
        Assert.AreEqual(AdapterFailure.UnknownAdapterVersion, catalog.Resolve(changedVersion).Failure);
    }
}
