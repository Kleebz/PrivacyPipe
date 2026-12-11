using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Application.Mail;
using PrivacyPipe.Application.Outbox;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Brokers.PilotFixtures;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Mail;
using PrivacyPipe.Infrastructure.Outbox;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
[DoNotParallelize]
public sealed class PilotFixtureIntegrationTests
{
    [TestMethod]
    public async Task ReviewedFixtureRoutesProduceScopedPreviewsAndNoExternalSubmission()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = new WorkflowFixture.Clock(new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var registry = new BrokerRegistryService(new BrokerRegistryRepository(context), clock);
        var metadata = new PilotFixtureRegistry(clock.Now);
        var imported = await registry.ImportReviewedAsync(metadata.Import(), ct);
        Assert.AreEqual(3, imported.OrganizationsAdded);
        Assert.AreEqual(3, imported.SitesAdded);
        var profiles = new ProfileService(new ProfileRepository(context, protector, clock), clock);
        var owner = new OperatorId(Guid.NewGuid());
        var profile = await profiles.CreateAsync(owner, AuthorizationKind.Self, ProfileScope.Discovery | ProfileScope.Removal,
            true, new ProfileDetails("Synthetic Pilot Identity", email: "fixture@example.invalid", phone: "+12025550100"), ct);
        var observation = new ObservedRecord(Guid.NewGuid(), new ObservedIdentity("Synthetic Pilot Identity",
            "fixture@example.invalid", "+12025550100"), clock.Now, clock.Now);
        var batch = AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates([observation]));
        var catalog = new AdapterCatalog([new DirectoryEmailFixtureAdapter(metadata, [new(profile.Id, "1.0", batch)]),
            new ManualFormFixtureAdapter(metadata, [new(profile.Id, "2.0", batch)]), new DirectInquiryFixtureAdapter(metadata)]);
        var directory = metadata.DirectoryEmail.Id;
        var manual = metadata.ManualForm.Id;
        var direct = metadata.DirectInquiry.Id;
        using var pipeline = new DiscoveryPipeline(registry, profiles, catalog, new DiscoveryRepository(context, protector, clock), clock);
        var runs = await pipeline.RunBatchAsync(owner, profile.Id,
            [new(Guid.NewGuid(), directory), new(Guid.NewGuid(), manual), new(Guid.NewGuid(), direct)], ct);
        Assert.AreEqual(DiscoveryRunStatus.Findings, runs[0].Status);
        Assert.AreEqual(1, runs[0].HighCount);
        Assert.AreEqual(DiscoveryRunStatus.Inaccessible, runs[1].Status);
        Assert.AreEqual(AdapterFailure.ChangedProcedure, runs[1].Failure);
        Assert.AreEqual(DiscoveryRunStatus.Unsupported, runs[2].Status);

        var preview = new FixturePlanPreviewService(registry, profiles, catalog);
        var query = new RequestPlanQuery(profile.Id, directory, RequestPlanPurpose.MatchedRemoval, observation.Id);
        var planned = await preview.PreviewAsync(owner, query, ct);
        Assert.AreEqual(PreviewStatus.ReadyForDryRunReview, planned.Status);
        Assert.AreEqual(BrokerChannelKind.OptOutEmail, planned.Plan!.Channel);
        Assert.DoesNotContain("Synthetic Pilot Identity", planned.SyntheticText!);
        var changed = await preview.PreviewAsync(owner, query with { SiteId = manual }, ct);
        Assert.AreEqual(PreviewStatus.HumanReviewRequired, changed.Status);
        Assert.AreEqual(AdapterFailure.ChangedProcedure, changed.Reason);
        Assert.IsNull(changed.Plan);
        var inquiry = await preview.PreviewAsync(owner, new(profile.Id, direct, RequestPlanPurpose.DirectInquiry, null), ct);
        Assert.AreEqual(PreviewStatus.ReadyForDryRunReview, inquiry.Status);
        Assert.IsNull(inquiry.Plan!.CandidateId);
        StringAssert.Contains(inquiry.SyntheticText!, "whether a record exists");
        Assert.AreEqual(PreviewStatus.ProfileDenied, (await preview.PreviewAsync(new OperatorId(Guid.NewGuid()), query, ct)).Status);

        var attachment = await new CaseLifecycle(context, clock).AttachAsync(owner, profile.Id, directory, observation.Id, ct);
        var request = new PolicyRequest(owner, profile.Id, attachment.Attempt!.Value, directory,
            planned.Plan.Channel, ContactPurpose.InitialRemoval, false);
        var decision = await new LocalPolicyJournal(context, clock, new()).EvaluateAsync(request, false, ct);
        Assert.AreEqual(PolicyReason.DryRunEligible, decision.Reason);
        var payload = (await new ProtectedEvidenceStore(context, protector, clock).AddAsync(owner, profile.Id,
            EvidenceCategory.Correspondence, "synthetic-pilot-preview", ct))!.Value;
        var outbox = new LocalOutbox(context, clock, new());
        var intent = (await outbox.EnqueueAsync(new(request, 0, payload), ct)).Id!.Value;
        await outbox.ReserveAsync(owner, profile.Id, intent, ct);
        Assert.AreEqual(IntentState.DryRunCompleted, (await outbox.CompleteDryRunAsync(owner, profile.Id, intent, ct))!.State);
        var site = (await registry.GetSiteAsync(directory, ct))!;
        var email = FixtureMailRequest.Prepare(intent, site);
        var fake = new FixtureMailbox(clock);
        Assert.AreEqual(MailSubmissionStatus.DryRunBlocked, (await new FixtureEmailPort(fake).SubmitAsync(email, ct)).Status);
        Assert.AreEqual(0, fake.SubmissionCount);
        Assert.DoesNotContain("fixture@example.invalid", email.PlainText);
        var expected = FixtureResponseClassifier.Classify(new(new("fixture-reply"), new("fixture-thread"),
            "<fixture-reply@broker.invalid>", "<fixture-sent@broker.invalid>", email.Correlation,
            email.Recipient, clock.Now, "Synthetic fixture: no record found.", false, true));
        Assert.AreEqual(FixtureResponseKind.NoRecord, expected.Kind); // Expected fictional response, not a real receipt.
        await profiles.RevokeAsync(owner, profile.Id, ct);
        Assert.AreEqual(PreviewStatus.ProfileDenied, (await preview.PreviewAsync(owner, query, ct)).Status);
    }
}
