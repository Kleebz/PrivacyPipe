using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Review;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
public sealed class SyntheticAttemptIntegrationTests
{
    [TestMethod]
    public async Task EarlyResponseDeadlinePendingActionRevocationAndUnknownAreDurable()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        var clock = new WorkflowFixture.Clock(new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero));
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var evidence = new ProtectedEvidenceStore(context, protector, clock);
        var store = new SyntheticAttemptStore(context, clock, new());

        async Task<SyntheticAttemptPlan> Plan(string suffix, bool unknown = false)
        {
            var request = await WorkflowFixture.CreateAsync(context, clock, suffix, ct);
            var payload = await evidence.AddAsync(request.Owner, request.Profile, EvidenceCategory.Correspondence, "synthetic-payload", ct);
            var plan = new SyntheticAttemptPlan(request.Owner, request.Profile, request.Attempt, request.Site, request.Channel, payload!.Value, unknown);
            Assert.IsTrue(await store.RegisterAsync(plan, ct));
            Assert.IsTrue(await store.RegisterAsync(plan, ct));
            return plan;
        }
        Task<bool> Queue(SyntheticAttemptPlan plan, SyntheticAttemptEvent evt) =>
            store.QueueEventAsync(plan.Owner, plan.Profile, plan.Attempt, evt, ct);

        var early = await Plan("workflow-early");
        var response = (await evidence.AddAsync(early.Owner, early.Profile, EvidenceCategory.Correspondence, "synthetic-no-record", ct))!.Value;
        var evt = new SyntheticAttemptEvent(Guid.NewGuid(), SyntheticEventKind.NoRecord, response);
        Assert.IsTrue(await Queue(early, evt));
        Assert.IsTrue(await Queue(early, evt));
        var finished = await store.TickAsync(early.Attempt, ct);
        Assert.AreEqual(AttemptStatus.Closed, finished.Status);
        Assert.AreEqual(AttemptOutcome.NoRecord, finished.Outcome);
        Assert.AreEqual(finished, await store.TickAsync(early.Attempt, ct));
        int processed = await context.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM privacypipe.synthetic_attempt_events WHERE "AttemptId" = {early.Attempt.Value} AND "ProcessedAt" IS NOT NULL
            """).SingleAsync(ct);
        Assert.AreEqual(1, processed);
        int reservation = await context.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM privacypipe.policy_decisions WHERE "AttemptId" = {early.Attempt.Value} AND "Reserved"
            """).SingleAsync(ct);
        Assert.AreEqual(1, reservation);

        var delayed = await Plan("workflow-delayed");
        DateTimeOffset started = clock.Now;
        var wait = await store.TickAsync(delayed.Attempt, ct);
        Assert.AreEqual(AttemptStatus.AwaitingResponse, wait.Status);
        Assert.AreEqual(started.AddDays(14), wait.DueAt);
        var reviewId = Guid.NewGuid();
        Assert.IsTrue(await Queue(delayed, new(reviewId, SyntheticEventKind.PendingAction)));
        Assert.AreEqual(AttemptStatus.AwaitingAction, (await store.TickAsync(delayed.Attempt, ct)).Status);
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Queue(delayed, new(Guid.NewGuid(), SyntheticEventKind.ActionResolved)));
        var queue = new PendingActionStore(context, clock);
        Assert.AreEqual(ReviewResolutionStatus.Recorded, (await queue.ResolveAsync(delayed.Owner, reviewId, new(1, ReviewDecision.Approve), ct)).Status);
        Assert.AreEqual(AttemptStatus.AwaitingResponse, (await store.TickAsync(delayed.Attempt, ct)).Status);
        var policy = new LocalPolicyJournal(context, clock, new());
        Assert.IsTrue(await policy.SetAttemptControlsAsync(delayed.Owner, delayed.Profile, delayed.Attempt,
            new(AcknowledgedDeadline: started.AddDays(21)), ct));
        clock.Now = started.AddDays(14);
        Assert.AreEqual(AttemptStatus.AwaitingResponse, (await store.TickAsync(delayed.Attempt, ct)).Status);
        clock.Now = started.AddDays(21);
        Assert.AreEqual(AttemptStatus.FollowUpDue, (await store.TickAsync(delayed.Attempt, ct)).Status);
        Assert.AreEqual(AttemptOutcome.Cancelled, (await store.CancelAsync(delayed.Attempt, ct)).Outcome);

        var unknown = await Plan("workflow-unknown", true);
        Assert.AreEqual(AttemptStatus.DeliveryUnknown, (await store.TickAsync(unknown.Attempt, ct)).Status);
        Assert.AreEqual(AttemptStatus.DeliveryUnknown, (await store.TickAsync(unknown.Attempt, ct)).Status);
        var receipt = (await evidence.AddAsync(unknown.Owner, unknown.Profile, EvidenceCategory.Correspondence, "synthetic-receipt", ct))!.Value;
        var unknownResponse = (await evidence.AddAsync(unknown.Owner, unknown.Profile, EvidenceCategory.Correspondence, "synthetic-no-record", ct))!.Value;
        Assert.IsTrue(await Queue(unknown, new(Guid.NewGuid(), SyntheticEventKind.NoRecord, unknownResponse)));
        Assert.AreEqual(AttemptStatus.DeliveryUnknown, (await store.TickAsync(unknown.Attempt, ct)).Status);
        Assert.IsTrue(await Queue(unknown, new(Guid.NewGuid(), SyntheticEventKind.DeliveryConfirmed, receipt)));
        Assert.AreEqual(AttemptOutcome.NoRecord, (await store.TickAsync(unknown.Attempt, ct)).Outcome);
        reservation = await context.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM privacypipe.policy_decisions WHERE "AttemptId" = {unknown.Attempt.Value} AND "Reserved"
            """).SingleAsync(ct);
        Assert.AreEqual(1, reservation);

        var revoked = await Plan("workflow-revoked");
        await new ProfileService(new ProfileRepository(context, protector, clock), clock).RevokeAsync(revoked.Owner, revoked.Profile, ct);
        Assert.AreEqual(AttemptOutcome.Cancelled, (await store.TickAsync(revoked.Attempt, ct)).Outcome);
        Assert.AreEqual(0, await context.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM privacypipe.action_intents WHERE "AttemptId" = {revoked.Attempt.Value}
            """).SingleAsync(ct));
    }
}
