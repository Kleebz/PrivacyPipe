using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Application.Mail;
using PrivacyPipe.Application.Outbox;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Brokers.PilotFixtures;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Mail.Outlook;
using PrivacyPipe.Infrastructure.Outbox;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Workflows;
using PrivacyPipe.Worker;
using PrivacyPipe.Workflows;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
[TestCategory("TemporalIntegration")]
public sealed class PilotGateIntegrationTests
{
    private const string Site = "pilot-fixture-directory-email";

    [TestMethod]
    public async Task FixtureDiscoveryThroughMockRepliesPersistsBeforeRestart()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = new WorkflowFixture.Clock(DateTimeOffset.UtcNow.AddSeconds(-1));
        var registry = new BrokerRegistryService(new BrokerRegistryRepository(context), clock);
        var metadata = new PilotFixtureRegistry(clock.Now);
        await registry.ImportReviewedAsync(metadata.Import(), ct);
        var profiles = new ProfileService(new ProfileRepository(context, protector, clock), clock);
        var client = await LocalTemporal.FromEnvironment().ConnectAsync(ct);
        var gateway = new SyntheticWorkflowClient(client);
        var limits = new PolicyLimits(2, 10);
        var cases = new List<(AttemptId Attempt, OperatorId Owner, MailboxId Mailbox, FixtureMailRequest Mail,
            OutlookFixtureProvider Provider, OutlookFixtureTestTransport Mock, string Reply)>();

        foreach (bool removal in new[] { true, false })
        {
            var owner = new OperatorId(Guid.NewGuid());
            var profile = await profiles.CreateAsync(owner, AuthorizationKind.Self, ProfileScope.Discovery | ProfileScope.Removal,
                true, new ProfileDetails("Synthetic Pilot Gate", email: "fixture@example.invalid", phone: "+12025550100"), ct);
            var observation = new ObservedRecord(Guid.NewGuid(), new ObservedIdentity("Synthetic Pilot Gate",
                "fixture@example.invalid", "+12025550100"), clock.Now, clock.Now);
            var catalog = new AdapterCatalog([new DirectoryEmailFixtureAdapter(metadata,
                [new(profile.Id, "1.0", AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates([observation])))])]);
            using var pipeline = new DiscoveryPipeline(registry, profiles, catalog, new DiscoveryRepository(context, protector, clock), clock);
            var run = (await pipeline.RunBatchAsync(owner, profile.Id, [new(Guid.NewGuid(), metadata.DirectoryEmail.Id)], ct)).Single();
            Assert.AreEqual(1, run.HighCount);
            var preview = await new FixturePlanPreviewService(registry, profiles, catalog).PreviewAsync(owner,
                new(profile.Id, metadata.DirectoryEmail.Id, RequestPlanPurpose.MatchedRemoval, observation.Id), ct);
            Assert.AreEqual(PreviewStatus.ReadyForDryRunReview, preview.Status);
            var lifecycle = new CaseLifecycle(context, clock);
            var attempt = (await lifecycle.AttachAsync(owner, profile.Id, metadata.DirectoryEmail.Id, observation.Id, ct)).Attempt!.Value;
            var request = new PolicyRequest(owner, profile.Id, attempt, metadata.DirectoryEmail.Id, preview.Plan!.Channel, ContactPurpose.InitialRemoval, false);
            var journal = new LocalPolicyJournal(context, clock, limits);
            Assert.AreEqual(PolicyReason.LiveDisabled, (await journal.EvaluateAsync(request with { DryRun = false }, false, ct)).Reason);
            var payload = (await new ProtectedEvidenceStore(context, protector, clock).AddAsync(owner, profile.Id,
                EvidenceCategory.Correspondence, "synthetic-pilot-gate", ct))!.Value;
            var store = new SyntheticAttemptStore(context, clock, limits);
            Assert.IsTrue(await store.RegisterAsync(new(owner, profile.Id, attempt, request.Site, request.Channel, payload, true), ct));
            var checkedState = await lifecycle.AdvanceAsync(owner, profile.Id, attempt, 1, AttemptStatus.PolicyChecked, AttemptOutcome.None, null, ct);
            await lifecycle.AdvanceAsync(owner, profile.Id, attempt, checkedState!.Revision, AttemptStatus.Prepared, AttemptOutcome.None, null, ct);
            var outbox = new LocalOutbox(context, clock, limits);
            var action = (await outbox.EnqueueAsync(new(request, 0, payload, true), ct)).Id!.Value;
            await outbox.ReserveAsync(owner, profile.Id, action, ct);
            await outbox.RecordSyntheticStartAsync(owner, profile.Id, action, ct);

            var mock = new OutlookFixtureTestTransport(clock);
            var provider = new OutlookFixtureProvider(context, protector, mock, mock, clock);
            var mailbox = await provider.RegisterAsync(owner, new(Guid.NewGuid(), Guid.NewGuid(), OutlookAccountKind.Personal), true, ct);
            await provider.AuthorizeFixtureAsync(owner, mailbox, true, ct);
            var mail = FixtureMailRequest.Prepare(action, metadata.DirectoryEmail);
            Assert.AreEqual(MailSubmissionStatus.DryRunBlocked, (await provider.SubmitFixtureAsync(owner, mailbox, mail, ct)).Status);
            Assert.AreEqual(0, mock.TransportCalls);
            mock.Responses.Enqueue(new(removal ? 202 : 503));
            var expected = removal ? MailSubmissionStatus.AcceptedAwaitingReceipt : MailSubmissionStatus.DeliveryUnknown;
            Assert.AreEqual(expected, (await provider.SubmitFixtureAsync(owner, mailbox, mail, ct, false)).Status);
            Assert.AreEqual(expected, (await provider.SubmitFixtureAsync(owner, mailbox, mail, ct, false)).Status);
            Assert.AreEqual(1, mock.TransportCalls);
            mock.Responses.Enqueue(new(200, OutlookFixtureTestTransport.Receipt(action, mail.Recipient)));
            Assert.AreEqual(MailSubmissionStatus.Accepted, (await provider.LookupFixtureAsync(owner, mailbox, action, ct)).Status);
            var handle = await gateway.EnsureStartedAsync(attempt);
            Assert.AreEqual(handle.Id, (await gateway.EnsureStartedAsync(attempt)).Id);
            cases.Add((attempt, owner, mailbox, mail, provider, mock,
                removal ? "Synthetic fixture: removal confirmed." : "Synthetic fixture: no record found."));
        }

        using (var stop = CancellationTokenSource.CreateLinkedTokenSource(ct))
        using (var worker = LocalTemporal.CreateSyntheticWorker(client, SyntheticActivities.ForIsolatedTests()))
        {
            var running = worker.ExecuteAsync(stop.Token);
            try
            {
                foreach (var item in cases)
                {
                    while ((AttemptStatus)await context.Database.SqlQuery<int>($"""
                        SELECT "Status" AS "Value" FROM privacypipe.attempts WHERE "Id"={item.Attempt.Value}
                        """).SingleAsync(ct) != AttemptStatus.DeliveryUnknown)
                        await Task.Delay(50, ct);
                }
            }
            finally
            {
                await stop.CancelAsync();
                await Assert.ThrowsAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(15)));
            }
        }

        foreach (var item in cases)
        {
            var reply = OutlookFixtureTestTransport.Reply(item.Mail.Action, item.Mail.Recipient, item.Reply, received: clock.Now);
            item.Mock.Responses.Enqueue(new(200, OutlookFixtureTestTransport.Page(OutlookFixtureTestTransport.Cursor("gate-page"), reply, reply)));
            var page = (await item.Provider.ReadPageAsync(item.Owner, item.Mailbox, ct)).Page!;
            var batch = await item.Provider.ProcessPageAsync(item.Owner, page, ct);
            Assert.AreEqual(ResponseBatchStatus.Committed, batch.Status);
            Assert.AreEqual(1, batch.NewMessages);
            Assert.AreEqual(1, batch.Duplicates);
            Assert.AreEqual(item.Attempt, batch.WakeAttempts!.Single());
            await gateway.WakeAsync(item.Attempt);
            await gateway.WakeAsync(item.Attempt);
            Assert.AreEqual(1, item.Mock.Operations.Count(operation => operation == FixtureGraphOperation.SubmitSynthetic));
        }
    }

    [TestMethod]
    [TestCategory("AfterRestart")]
    public async Task RestartClosesBothFixtureCasesExactlyOnce()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        var attempts = await context.Database.SqlQuery<Guid>($"""
            SELECT "AttemptId" AS "Value" FROM privacypipe.synthetic_attempt_plans WHERE "SiteId"={Site}
            """).ToListAsync(ct);
        Assert.AreEqual(2, attempts.Count);
        var client = await LocalTemporal.FromEnvironment().ConnectAsync(ct);
        var gateway = new SyntheticWorkflowClient(client);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var worker = LocalTemporal.CreateSyntheticWorker(client, SyntheticActivities.ForIsolatedTests());
        var running = worker.ExecuteAsync(stop.Token);
        try
        {
            List<AttemptOutcome> outcomes = [];
            foreach (var id in attempts)
            {
                var result = await (await gateway.EnsureStartedAsync(new(id))).GetResultAsync().WaitAsync(ct);
                Assert.AreEqual(AttemptStatus.Closed, result.Status);
                outcomes.Add(result.Outcome);
                Assert.AreEqual((int)result.Outcome, await context.Database.SqlQuery<int>($"""
                    SELECT "Outcome" AS "Value" FROM privacypipe.attempts WHERE "Id"={id}
                    """).SingleAsync(ct));
                Assert.AreEqual(1, await context.Database.SqlQuery<int>($"""
                    SELECT count(*)::int AS "Value" FROM privacypipe.policy_decisions WHERE "AttemptId"={id} AND "Reserved"
                    """).SingleAsync(ct));
                Assert.AreEqual(2, await context.Database.SqlQuery<int>($"""
                    SELECT count(*)::int AS "Value" FROM privacypipe.synthetic_attempt_events WHERE "AttemptId"={id} AND "ProcessedAt" IS NOT NULL
                    """).SingleAsync(ct));
                Assert.AreEqual(1, await context.Database.SqlQuery<int>($"""
                    SELECT count(*)::int AS "Value" FROM privacypipe.action_intents WHERE "AttemptId"={id} AND "State"={(int)IntentState.SyntheticConfirmed}
                    """).SingleAsync(ct));
            }
            CollectionAssert.AreEquivalent(new[] { AttemptOutcome.Removed, AttemptOutcome.NoRecord }, outcomes);
        }
        finally
        {
            await stop.CancelAsync();
            await Assert.ThrowsAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(15)));
        }
    }
}
