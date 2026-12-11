using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Paperwork;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Monitoring;
using PrivacyPipe.Infrastructure.Paperwork;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Review;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
[DoNotParallelize]
public sealed class PendingActionIntegrationTests
{
    [TestMethod]
    public async Task ScopedApprovalsBindEvidenceAndDestinationAndOnlyResumeWhenAllCurrent()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        await using var other = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = new WorkflowFixture.Clock(new(2025, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var evidence = new ProtectedEvidenceStore(db, protector, clock);
        // This test's virtual calendar precedes other fixtures; no interference with their daily-cap tests.
        var workflow = new SyntheticAttemptStore(db, clock, new(globalDaily: 100));
        var queue = new PendingActionStore(db, clock);
        var second = new PendingActionStore(other, clock);
        var profiles = new ProfileService(new ProfileRepository(db, protector, clock), clock);
        const string sensitive = "synthetic-private-document-reference";
        var draftService = new PaperworkService(queue, profiles, new RecurrenceJournal(db), clock);

        async Task<SyntheticAttemptPlan> Start(string suffix)
        {
            var request = await WorkflowFixture.CreateAsync(db, clock, suffix, ct, fixtureProtector: protector);
            var payload = (await evidence.AddAsync(request.Owner, request.Profile, EvidenceCategory.Correspondence, "synthetic-payload", ct))!.Value;
            var plan = new SyntheticAttemptPlan(request.Owner, request.Profile, request.Attempt, request.Site, request.Channel, payload);
            Assert.IsTrue(await workflow.RegisterAsync(plan, ct));
            Assert.AreEqual(AttemptStatus.AwaitingResponse, (await workflow.TickAsync(plan.Attempt, ct)).Status);
            return plan;
        }

        async Task<PendingActionDetail> Request(SyntheticAttemptPlan plan, PendingActionKind kind, EvidenceId? reference, int days = 7)
        {
            var request = new PendingActionRequest(Guid.NewGuid(), kind, reference, clock.Now.AddDays(days));
            var action = await queue.RequestAsync(plan.Owner, plan.Profile, plan.Attempt, request, ct);
            Assert.IsNotNull(action);
            Assert.AreEqual(action, await queue.RequestAsync(plan.Owner, plan.Profile, plan.Attempt, request, ct));
            Assert.AreEqual(AttemptStatus.AwaitingAction, (await workflow.TickAsync(plan.Attempt, ct)).Status);
            return action;
        }

        var blocked = await Start("review-blocked");
        var doc = (await evidence.AddAsync(blocked.Owner, blocked.Profile, EvidenceCategory.Verification, sensitive, ct))!.Value;
        var review = await Request(blocked, PendingActionKind.SensitiveDocument, doc);
        var draft = await draftService.PrepareAsync(blocked.Owner, blocked.Profile, blocked.Attempt, Guid.NewGuid(),
            PaperworkTemplate.RemovalRequest, null, clock.Now.AddDays(2), ct);
        Assert.IsNotNull(draft);
        var paperwork = (await queue.FindAsync(blocked.Owner, draft.ReviewId, ct))!;
        Assert.AreEqual(AttemptStatus.AwaitingAction, (await workflow.TickAsync(blocked.Attempt, ct)).Status);
        var protectedDraft = await draftService.PreviewAsync(blocked.Owner, review.Notice.Id, ct);
        Assert.IsNotNull(protectedDraft);
        Assert.AreEqual(PaperworkTemplate.IdentityDocumentReview, protectedDraft.Template);
        Assert.DoesNotContain(sensitive, JsonSerializer.Serialize(protectedDraft));
        Assert.DoesNotContain("Synthetic Workflow", JsonSerializer.Serialize(protectedDraft));
        var unrelated = await Start("review-unrelated");
        var stranger = unrelated.Owner;
        Assert.IsNull(await second.FindAsync(stranger, review.Notice.Id, ct));
        Assert.IsEmpty(await second.ListAsync(stranger, 0, 100, ct));
        Assert.IsNull(await queue.GetEvidenceAsync(stranger, review.Notice.Id, evidence, ct));
        var authorizedEvidence = await queue.GetEvidenceAsync(blocked.Owner, review.Notice.Id, evidence, ct);
        Assert.AreEqual(sensitive, authorizedEvidence!.Reference);
        Assert.AreEqual(ReviewResolutionStatus.NotFound,
            (await second.ResolveAsync(stranger, review.Notice.Id, new(1, ReviewDecision.Approve, doc, review.Destination), ct)).Status);
        Assert.AreEqual(ReviewResolutionStatus.BindingMismatch,
            (await second.ResolveAsync(blocked.Owner, review.Notice.Id, new(1, ReviewDecision.Approve), ct)).Status);
        Assert.AreEqual(ReviewResolutionStatus.BindingMismatch,
            (await second.ResolveAsync(blocked.Owner, review.Notice.Id, new(1, ReviewDecision.Approve, doc, "https://other.fixture.invalid"), ct)).Status);
        Assert.AreEqual(ReviewResolutionStatus.BindingMismatch,
            (await second.ResolveAsync(blocked.Owner, review.Notice.Id, new(1, ReviewDecision.Approve, EvidenceId.New(), review.Destination), ct)).Status);

        string notice = JsonSerializer.Serialize(await second.ListAsync(blocked.Owner, 0, 100, ct));
        Assert.DoesNotContain(sensitive, notice);
        Assert.DoesNotContain(review.Destination, notice);
        Assert.DoesNotContain(doc.Value.ToString(), notice);
        var approval = new PendingActionResolution(1, ReviewDecision.Approve, doc, review.Destination);
        var outcomes = await Task.WhenAll(queue.ResolveAsync(blocked.Owner, review.Notice.Id, approval, ct),
            second.ResolveAsync(blocked.Owner, review.Notice.Id, approval, ct));
        CollectionAssert.AreEquivalent(new[] { ReviewResolutionStatus.Recorded, ReviewResolutionStatus.Conflict }, outcomes.Select(r => r.Status).ToArray());
        Assert.AreEqual(blocked.Attempt, outcomes.Single(r => r.Status == ReviewResolutionStatus.Recorded).WakeAttempt);
        Assert.AreEqual(AttemptStatus.AwaitingAction, (await workflow.TickAsync(blocked.Attempt, ct)).Status);

        // The blocked case does not stop an unrelated synthetic case finishing independently.
        var noRecord = (await evidence.AddAsync(unrelated.Owner, unrelated.Profile, EvidenceCategory.Correspondence, "synthetic-no-record", ct))!.Value;
        Assert.IsTrue(await workflow.QueueEventAsync(unrelated.Owner, unrelated.Profile, unrelated.Attempt,
            new(Guid.NewGuid(), SyntheticEventKind.NoRecord, noRecord), ct));
        Assert.AreEqual(AttemptOutcome.NoRecord, (await workflow.TickAsync(unrelated.Attempt, ct)).Outcome);

        var policy = new LocalPolicyJournal(db, clock, new());
        await policy.SetPauseAsync(null, true, ct);
        try
        {
            Assert.AreEqual(ReviewResolutionStatus.Recorded,
                (await queue.ResolveAsync(blocked.Owner, paperwork.Notice.Id, new(1, ReviewDecision.Approve), ct)).Status);
            Assert.AreEqual(AttemptStatus.AwaitingAction, (await workflow.TickAsync(blocked.Attempt, ct)).Status);
        }
        finally { await policy.SetPauseAsync(null, false, ct); }
        Assert.AreEqual(AttemptStatus.AwaitingResponse, (await workflow.TickAsync(blocked.Attempt, ct)).Status);
        Assert.AreEqual(PendingActionStatus.Consumed, (await second.FindAsync(blocked.Owner, review.Notice.Id, ct))!.Notice.Status);
        Assert.AreEqual(PendingActionStatus.Consumed, (await second.FindAsync(blocked.Owner, paperwork.Notice.Id, ct))!.Notice.Status);
        Assert.AreEqual(1, await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*)::int AS "Value" FROM privacypipe.policy_decisions WHERE "AttemptId"={blocked.Attempt.Value} AND "Reserved"
            """).SingleAsync(ct));

        var expiring = await Start("review-expiring");
        var expired = await Request(expiring, PendingActionKind.AccessRestriction, null, 1);
        var late = await Request(expiring, PendingActionKind.IdentityVerification, null, 1);
        var expiringDraft = await draftService.PrepareAsync(expiring.Owner, expiring.Profile, expiring.Attempt, Guid.NewGuid(),
            PaperworkTemplate.RemovalRequest, null, clock.Now.AddDays(1), ct);
        Assert.IsNotNull(expiringDraft);
        Assert.AreEqual(AttemptStatus.AwaitingAction, (await workflow.TickAsync(expiring.Attempt, ct)).Status);
        Assert.AreEqual(ReviewResolutionStatus.Recorded,
            (await queue.ResolveAsync(expiring.Owner, late.Notice.Id, new(1, ReviewDecision.Approve), ct)).Status);
        clock.Now = expired.Notice.ExpiresAt;
        Assert.IsNull(await draftService.PreviewAsync(expiring.Owner, expiringDraft.ReviewId, ct));
        Assert.AreEqual(ReviewResolutionStatus.Expired,
            (await queue.ResolveAsync(expiring.Owner, expiringDraft.ReviewId, new(1, ReviewDecision.Approve), ct)).Status);
        Assert.AreEqual(ReviewResolutionStatus.Expired,
            (await queue.ResolveAsync(expiring.Owner, expired.Notice.Id, new(1, ReviewDecision.Approve), ct)).Status);
        Assert.AreEqual(PendingActionStatus.Expired, (await second.FindAsync(expiring.Owner, late.Notice.Id, ct))!.Notice.Status);
        Assert.AreEqual(AttemptStatus.AwaitingAction, (await workflow.TickAsync(expiring.Attempt, ct)).Status);

        var rejected = await Start("review-rejected");
        var rejectedAction = await Request(rejected, PendingActionKind.Paperwork, null);
        Assert.AreEqual(ReviewResolutionStatus.Recorded,
            (await queue.ResolveAsync(rejected.Owner, rejectedAction.Notice.Id, new(1, ReviewDecision.Reject), ct)).Status);
        Assert.AreEqual(AttemptStatus.AwaitingAction, (await workflow.TickAsync(rejected.Attempt, ct)).Status);
        Assert.AreEqual(ReviewResolutionStatus.Conflict,
            (await queue.ResolveAsync(rejected.Owner, rejectedAction.Notice.Id, new(2, ReviewDecision.Approve), ct)).Status);

        var revoked = await Start("review-revoked");
        var revokeAction = await Request(revoked, PendingActionKind.IdentityVerification, null);
        Assert.AreEqual(ReviewResolutionStatus.Recorded,
            (await queue.ResolveAsync(revoked.Owner, revokeAction.Notice.Id, new(1, ReviewDecision.Approve), ct)).Status);
        await profiles.RevokeAsync(revoked.Owner, revoked.Profile, ct);
        Assert.IsNull(await second.FindAsync(revoked.Owner, revokeAction.Notice.Id, ct));
        Assert.AreEqual(ReviewResolutionStatus.NotFound,
            (await second.ResolveAsync(revoked.Owner, revokeAction.Notice.Id, new(1, ReviewDecision.Approve), ct)).Status);
        Assert.AreEqual(AttemptOutcome.Cancelled, (await workflow.TickAsync(revoked.Attempt, ct)).Outcome);
    }
}
