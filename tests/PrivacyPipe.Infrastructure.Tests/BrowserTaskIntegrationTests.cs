using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Browser;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Browser;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Review;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
[DoNotParallelize]
public sealed class BrowserTaskIntegrationTests
{
    [TestMethod]
    public async Task DurableOfflineQueueHasScopedExpiringLeaseAndReviewOnlyOutcomes()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        await using var other = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        // Earlier isolated virtual window; do not contaminate other fixtures' conservative contact counters.
        var clock = new WorkflowFixture.Clock(new(2024, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var evidence = new ProtectedEvidenceStore(db, protector, clock);
        var workflow = new SyntheticAttemptStore(db, clock, new(globalDaily: 100));
        var store = new FixtureBrowserTaskStore(db, clock);
        var worker = new FixtureBrowserTaskStore(other, clock);
        async Task<SyntheticAttemptPlan> Start(string suffix, bool alternative = false)
        {
            var request = await WorkflowFixture.CreateAsync(db, clock, suffix, ct, formEmailAlternative: alternative);
            var payload = (await evidence.AddAsync(request.Owner, request.Profile, EvidenceCategory.Correspondence, "synthetic-form-preview", ct))!.Value;
            var plan = new SyntheticAttemptPlan(request.Owner, request.Profile, request.Attempt, request.Site, request.Channel, payload);
            Assert.IsTrue(await workflow.RegisterAsync(plan, ct));
            Assert.AreEqual(AttemptStatus.AwaitingResponse, (await workflow.TickAsync(plan.Attempt, ct)).Status);
            return plan;
        }
        async Task<BrowserTaskView> Queue(SyntheticAttemptPlan plan, BrowserFixtureScenario scenario, int minutes = 60)
        {
            var id = Guid.NewGuid();
            var due = clock.Now.AddMinutes(minutes);
            var task = await store.EnqueueAsync(plan.Owner, plan.Profile, plan.Attempt, id, scenario, due, ct);
            Assert.IsNotNull(task);
            Assert.AreEqual(task, await store.EnqueueAsync(plan.Owner, plan.Profile, plan.Attempt, id, scenario, due, ct));
            return task;
        }

        var plan = await Start("browser-review");
        var queued = await Queue(plan, BrowserFixtureScenario.FormPreview);
        Assert.AreEqual(BrowserTaskState.Queued, (await worker.FindAsync(plan.Owner, queued.Id, ct))!.State);
        clock.Now = clock.Now.AddMinutes(10); // Offline task survives lack of worker.
        Assert.IsNull(await worker.AssignAsync(new(Guid.NewGuid()), queued.Id, ct));
        var credential = await store.AssignAsync(plan.Owner, queued.Id, ct);
        Assert.IsNotNull(credential);
        Assert.DoesNotContain(credential.Secret, credential.ToString());
        Assert.DoesNotContain(credential.Secret, System.Text.Json.JsonSerializer.Serialize(credential));
        Assert.IsNull(await worker.AssignAsync(plan.Owner, queued.Id, ct));
        Assert.IsNull(await worker.ClaimAsync(new(queued.Id, new string('0', 64)), ct));
        var task = await worker.ClaimAsync(credential, ct);
        Assert.AreEqual(queued.SessionReference, task!.SessionReference);
        Assert.IsNull(await worker.ClaimAsync(credential, ct));
        clock.Now = clock.Now.AddMinutes(6); // Lost worker lease does not erase checkpoint.
        Assert.IsFalse(await worker.CompleteAsync(credential, BrowserFixtureOutcome.PreviewPrepared, ct));
        var replacement = await store.AssignAsync(plan.Owner, queued.Id, ct);
        Assert.IsNotNull(replacement);
        Assert.AreNotEqual(credential.Secret, replacement.Secret);
        Assert.IsNull(await worker.ClaimAsync(credential, ct));
        Assert.AreEqual(task, await worker.ClaimAsync(replacement, ct));
        Assert.IsTrue(await worker.CompleteAsync(replacement, BrowserFixtureOutcome.RetryableFailure, ct));
        Assert.AreEqual(BrowserTaskState.Retryable, (await store.FindAsync(plan.Owner, queued.Id, ct))!.State);
        var retry = await store.AssignAsync(plan.Owner, queued.Id, ct);
        Assert.AreEqual(task, await worker.ClaimAsync(retry!, ct));
        Assert.IsTrue(await worker.CompleteAsync(retry!, BrowserFixtureOutcome.PreviewPrepared, ct));
        Assert.IsFalse(await worker.CompleteAsync(retry!, BrowserFixtureOutcome.PreviewPrepared, ct));
        Assert.AreEqual(BrowserTaskState.PreviewPrepared, (await store.FindAsync(plan.Owner, queued.Id, ct))!.State);

        async Task<BrowserTaskView> Finish(SyntheticAttemptPlan target, BrowserFixtureScenario scenario, BrowserFixtureOutcome outcome)
        {
            var view = await Queue(target, scenario);
            var lease = (await store.AssignAsync(target.Owner, view.Id, ct))!;
            Assert.IsNotNull(await worker.ClaimAsync(lease, ct));
            Assert.IsTrue(await worker.CompleteAsync(lease, outcome, ct));
            return (await store.FindAsync(target.Owner, view.Id, ct))!;
        }
        var blocked = await Finish(plan, BrowserFixtureScenario.UnexpectedNavigation, BrowserFixtureOutcome.NavigationDenied);
        Assert.AreEqual(BrowserTaskState.NavigationDenied, blocked.State);
        var challenge = await Finish(plan, BrowserFixtureScenario.Challenge, BrowserFixtureOutcome.ChallengeDetected);
        Assert.AreEqual(BrowserTaskState.ReviewRequired, challenge.State);
        Assert.AreEqual(AttemptStatus.AwaitingAction, (await workflow.TickAsync(plan.Attempt, ct)).Status);
        Assert.AreEqual(PendingActionKind.AccessRestriction, (await new PendingActionStore(db, clock).ListAsync(plan.Owner, 0, 50, ct)).Single().Kind);

        var alternate = await Start("browser-alternative", true);
        var offered = await Finish(alternate, BrowserFixtureScenario.Challenge, BrowserFixtureOutcome.ChallengeDetected);
        Assert.AreEqual(BrowserTaskState.AlternativeOffered, offered.State);
        Assert.AreEqual(BrokerChannelKind.OptOutEmail, offered.ReviewedAlternative);
        Assert.IsEmpty(await new PendingActionStore(db, clock).ListAsync(alternate.Owner, 0, 50, ct));
        var expired = await Queue(alternate, BrowserFixtureScenario.FormPreview, 1);
        var expiredGrant = (await store.AssignAsync(alternate.Owner, expired.Id, ct))!;
        clock.Now = clock.Now.AddMinutes(1);
        Assert.AreEqual(BrowserTaskState.Expired, (await worker.FindAsync(alternate.Owner, expired.Id, ct))!.State);
        Assert.IsNull(await worker.ClaimAsync(expiredGrant, ct));

        var revoked = await Queue(alternate, BrowserFixtureScenario.FormPreview);
        var revokedGrant = (await store.AssignAsync(alternate.Owner, revoked.Id, ct))!;
        Assert.IsNotNull(await worker.ClaimAsync(revokedGrant, ct));
        await new ProfileService(new ProfileRepository(db, protector, clock), clock).RevokeAsync(alternate.Owner, alternate.Profile, ct);
        Assert.IsFalse(await worker.CompleteAsync(revokedGrant, BrowserFixtureOutcome.PreviewPrepared, ct));
        Assert.IsNull(await store.FindAsync(alternate.Owner, revoked.Id, ct));

        // Every preview/challenge/alternative is local; no new contact slot or raw session state.
        Assert.AreEqual(2, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM privacypipe.policy_decisions WHERE "Reserved" AND ("AttemptId"={plan.Attempt.Value} OR "AttemptId"={alternate.Attempt.Value})
            """).SingleAsync(ct));
    }
}
