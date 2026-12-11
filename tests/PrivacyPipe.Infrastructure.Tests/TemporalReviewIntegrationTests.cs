using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Review;
using PrivacyPipe.Infrastructure.Workflows;
using PrivacyPipe.Worker;
using PrivacyPipe.Workflows;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
[TestCategory("TemporalIntegration")]
public sealed class TemporalReviewIntegrationTests
{
    [TestMethod]
    public async Task DurableReviewWakeResumesOnlyCurrentAuthorizationAfterWorkerOutage()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = timeout.Token;
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = TimeProvider.System;
        var evidence = new ProtectedEvidenceStore(db, protector, clock);
        var store = new SyntheticAttemptStore(db, clock, new());
        var review = new PendingActionStore(db, clock);
        var client = await LocalTemporal.FromEnvironment().ConnectAsync(ct);
        var gateway = new SyntheticWorkflowClient(client);
        async Task<SyntheticAttemptPlan> Plan(string suffix)
        {
            var fixture = await WorkflowFixture.CreateAsync(db, clock, suffix, ct);
            var data = (await evidence.AddAsync(fixture.Owner, fixture.Profile, EvidenceCategory.Correspondence, "synthetic-review-payload", ct))!.Value;
            var plan = new SyntheticAttemptPlan(fixture.Owner, fixture.Profile, fixture.Attempt, fixture.Site, fixture.Channel, data);
            Assert.IsTrue(await store.RegisterAsync(plan, ct));
            return plan;
        }
        async Task WaitState(AttemptId attempt, AttemptStatus status)
        {
            while ((AttemptStatus)await db.Database.SqlQuery<int>($"""
                SELECT "Status" AS "Value" FROM privacypipe.attempts WHERE "Id"={attempt.Value}
                """).SingleAsync(ct) != status)
                await Task.Delay(50, ct);
        }
        var allowed = await Plan("temporal-review-approved");
        var revoked = await Plan("temporal-review-revoked");
        var allowedHandle = await gateway.EnsureStartedAsync(allowed.Attempt);
        var revokedHandle = await gateway.EnsureStartedAsync(revoked.Attempt);
        Guid allowedReview = Guid.NewGuid(), revokedReview = Guid.NewGuid();

        using (var stop = CancellationTokenSource.CreateLinkedTokenSource(ct))
        using (var worker = LocalTemporal.CreateSyntheticWorker(client, SyntheticActivities.ForIsolatedTests()))
        {
            var running = worker.ExecuteAsync(stop.Token);
            try
            {
                foreach (var (plan, id) in new[] { (allowed, allowedReview), (revoked, revokedReview) })
                {
                    await WaitState(plan.Attempt, AttemptStatus.AwaitingResponse);
                    Assert.IsTrue(await store.QueueEventAsync(plan.Owner, plan.Profile, plan.Attempt,
                        new(id, SyntheticEventKind.PendingAction), ct));
                    await gateway.WakeAsync(plan.Attempt);
                    await WaitState(plan.Attempt, AttemptStatus.AwaitingAction);
                }
            }
            finally
            {
                await stop.CancelAsync();
                await Assert.ThrowsAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(15)));
            }
        }

        // Approval commits first; a wake carries no approval or identity data. Revoke the second profile while worker is offline.
        foreach (var (plan, id) in new[] { (allowed, allowedReview), (revoked, revokedReview) })
        {
            var accepted = await review.ResolveAsync(plan.Owner, id, new(1, ReviewDecision.Approve), ct);
            Assert.AreEqual(ReviewResolutionStatus.Recorded, accepted.Status);
            Assert.AreEqual(plan.Attempt, accepted.WakeAttempt);
            if (plan == revoked)
                await new ProfileService(new ProfileRepository(db, protector, clock), clock).RevokeAsync(plan.Owner, plan.Profile, ct);
            await gateway.WakeAsync(accepted.WakeAttempt!.Value);
            await gateway.WakeAsync(accepted.WakeAttempt.Value);
        }

        using (var stop = CancellationTokenSource.CreateLinkedTokenSource(ct))
        using (var worker = LocalTemporal.CreateSyntheticWorker(client, SyntheticActivities.ForIsolatedTests()))
        {
            var running = worker.ExecuteAsync(stop.Token);
            try
            {
                await WaitState(allowed.Attempt, AttemptStatus.AwaitingResponse);
                Assert.AreEqual(PendingActionStatus.Consumed, (await review.FindAsync(allowed.Owner, allowedReview, ct))!.Notice.Status);
                Assert.AreEqual(AttemptOutcome.Cancelled, (await revokedHandle.GetResultAsync().WaitAsync(ct)).Outcome);
                Assert.IsNull(await review.FindAsync(revoked.Owner, revokedReview, ct));
                var response = (await evidence.AddAsync(allowed.Owner, allowed.Profile, EvidenceCategory.Correspondence, "synthetic-no-record", ct))!.Value;
                Assert.IsTrue(await store.QueueEventAsync(allowed.Owner, allowed.Profile, allowed.Attempt,
                    new(Guid.NewGuid(), SyntheticEventKind.NoRecord, response), ct));
                await gateway.WakeAsync(allowed.Attempt);
                Assert.AreEqual(AttemptOutcome.NoRecord, (await allowedHandle.GetResultAsync().WaitAsync(ct)).Outcome);
                foreach (var plan in new[] { allowed, revoked })
                    Assert.AreEqual(1, await db.Database.SqlQuery<int>($"""
                        SELECT COUNT(*)::int AS "Value" FROM privacypipe.policy_decisions WHERE "AttemptId"={plan.Attempt.Value} AND "Reserved"
                        """).SingleAsync(ct));
            }
            finally
            {
                await stop.CancelAsync();
                await Assert.ThrowsAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(15)));
            }
        }
    }
}
