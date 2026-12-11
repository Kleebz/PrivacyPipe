using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Outbox;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Outbox;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Tests;

// These tests manipulate the same database-wide simulation controls. Their explicit
// Task.WhenAll races remain concurrent; unrelated test methods must not toggle the global pause.
[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
public sealed class OutboxIntegrationTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 1, 12, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task LogicalActionsReserveOnceAndRecoveryFixturesRemainDurable()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        await using var other = await TestDatabase.OpenVerifiedAsync(ct);
        var clock = new WorkflowFixture.Clock(Now);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var store = new ProtectedEvidenceStore(context, protector, clock);
        var outbox = new LocalOutbox(context, clock, new());
        var parallel = new LocalOutbox(other, clock, new());

        async Task<IntentRequest> Make(string suffix, bool exercise = false)
        {
            var request = await WorkflowFixture.CreateAsync(context, clock, suffix, ct);
            var evidence = await store.AddAsync(request.Owner, request.Profile, EvidenceCategory.Correspondence, "synthetic-intent-payload", ct);
            return new(request, 0, evidence!.Value, exercise);
        }

        var normal = await Make("outbox-normal");
        var pair = await Task.WhenAll(outbox.EnqueueAsync(normal, ct), parallel.EnqueueAsync(normal, ct));
        Assert.IsNotNull(pair[0].Id);
        Assert.AreEqual(pair[0].Id, pair[1].Id);
        var id = pair[0].Id!.Value;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            outbox.EnqueueAsync(normal with { SyntheticFaultExercise = true }, ct));
        Assert.IsNull(await outbox.FindAsync(new OperatorId(Guid.NewGuid()), normal.Policy.Profile, id, ct));
        var reserved = await Task.WhenAll(outbox.ReserveAsync(normal.Policy.Owner, normal.Policy.Profile, id, ct),
            parallel.ReserveAsync(normal.Policy.Owner, normal.Policy.Profile, id, ct));
        foreach (var reservation in reserved)
        {
            Assert.AreEqual(IntentState.Reserved, reservation!.State);
            Assert.AreEqual(2, reservation.Revision);
        }

        int reservations = await context.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM privacypipe.policy_decisions WHERE "AttemptId" = {normal.Policy.Attempt.Value} AND "Reserved"
            """).SingleAsync(ct);
        Assert.AreEqual(1, reservations);
        var dry = await outbox.CompleteDryRunAsync(normal.Policy.Owner, normal.Policy.Profile, id, ct);
        int dryReason = await context.Database.SqlQuery<int>($"""
            SELECT "Reason" AS "Value" FROM privacypipe.policy_decisions WHERE "Id" = {dry!.History[^1].PolicyDecisionId}
            """).SingleAsync(ct);
        Assert.AreEqual(IntentState.DryRunCompleted, dry.State, $"Policy reason: {(PolicyReason)dryReason}");
        Assert.IsTrue(dry.History.All(item => item.Evidence is null));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            outbox.RecordSyntheticStartAsync(normal.Policy.Owner, normal.Policy.Profile, id, ct));

        var pre = await Make("outbox-pre");
        var preId = (await outbox.EnqueueAsync(pre, ct)).Id!.Value;
        Assert.AreEqual(IntentState.Reserved, (await outbox.ReserveAsync(pre.Policy.Owner, pre.Policy.Profile, preId, ct))!.State);

        var uncertain = await Make("outbox-unknown", true);
        var uncertainId = (await outbox.EnqueueAsync(uncertain, ct)).Id!.Value;
        await outbox.ReserveAsync(uncertain.Policy.Owner, uncertain.Policy.Profile, uncertainId, ct);
        // Commit the fictional potential-effect marker, then abandon the exercise with no outcome.
        // No application sender exists, and no external side effect is performed.
        Assert.AreEqual(IntentState.SyntheticInProgress, (await outbox.RecordSyntheticStartAsync(uncertain.Policy.Owner,
            uncertain.Policy.Profile, uncertainId, ct))!.State);

        var revoked = await Make("outbox-revoked");
        var revokedId = (await outbox.EnqueueAsync(revoked, ct)).Id!.Value;
        await new ProfileService(new ProfileRepository(other, protector, clock), clock).RevokeAsync(revoked.Policy.Owner, revoked.Policy.Profile, ct);
        var blocked = await outbox.ReserveAsync(revoked.Policy.Owner, revoked.Policy.Profile, revokedId, ct);
        Assert.AreEqual(IntentState.Blocked, blocked!.State);
        var reason = await context.Database.SqlQuery<int>($"""
            SELECT "Reason" AS "Value" FROM privacypipe.policy_decisions WHERE "Id" = {blocked.History[^1].PolicyDecisionId}
            """).SingleAsync(ct);
        Assert.AreEqual((int)PolicyReason.Unauthorized, reason);
        var forbidden = await Make("outbox-live-disabled");
        var live = await outbox.EnqueueAsync(forbidden with { Policy = forbidden.Policy with { DryRun = false } }, ct);
        Assert.IsNull(live.Id);
        Assert.AreEqual(PolicyReason.LiveDisabled, live.Reason);
    }

    [TestMethod]
    [TestCategory("AfterRestart")]
    public async Task PreEffectAndUncertainStatesHaveDifferentRecoveryAndAudit()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        var clock = new WorkflowFixture.Clock(Now);
        var outbox = new LocalOutbox(context, clock, new());
        async Task<(OperatorId Owner, ProfileId Profile, ActionIntentId Id)> Find(string site)
        {
            Guid id = await context.Database.SqlQuery<Guid>($"""
                SELECT "Id" AS "Value" FROM privacypipe.action_intents WHERE "SiteId" = {site}
                """).SingleAsync(ct);
            Guid owner = await context.Database.SqlQuery<Guid>($"""
                SELECT "OwnerId" AS "Value" FROM privacypipe.action_intents WHERE "Id" = {id}
                """).SingleAsync(ct);
            Guid profile = await context.Database.SqlQuery<Guid>($"""
                SELECT "ProfileId" AS "Value" FROM privacypipe.action_intents WHERE "Id" = {id}
                """).SingleAsync(ct);
            return (new(owner), new(profile), new(id));
        }

        var pre = await Find("workflow-outbox-pre");
        var preState = await outbox.RecoverAsync(pre.Owner, pre.Profile, pre.Id, ct);
        Assert.AreEqual(IntentState.Reserved, preState!.State);
        Assert.AreEqual(2, preState.History.Count);
        Assert.AreEqual(IntentState.DryRunCompleted, (await outbox.CompleteDryRunAsync(pre.Owner, pre.Profile, pre.Id, ct))!.State);

        var uncertain = await Find("workflow-outbox-unknown");
        var unknown = await outbox.RecoverAsync(uncertain.Owner, uncertain.Profile, uncertain.Id, ct);
        Assert.AreEqual(IntentState.DeliveryUnknown, unknown!.State);
        CollectionAssert.AreEqual(new[] { IntentState.Pending, IntentState.Reserved, IntentState.SyntheticInProgress, IntentState.DeliveryUnknown },
            unknown.History.Select(item => item.State).ToArray());
        Assert.AreEqual(4, (await outbox.RecoverAsync(uncertain.Owner, uncertain.Profile, uncertain.Id, ct))!.Revision);
        Assert.AreEqual(IntentState.DeliveryUnknown, (await outbox.ReserveAsync(uncertain.Owner, uncertain.Profile, uncertain.Id, ct))!.State);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            outbox.RecordSyntheticStartAsync(uncertain.Owner, uncertain.Profile, uncertain.Id, ct));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            outbox.ReconcileSyntheticAsync(uncertain.Owner, uncertain.Profile, uncertain.Id, true, EvidenceId.New(), ct));
        using var keys = TestProtectionKeys.Create();
        var store = new ProtectedEvidenceStore(context, new AuthenticatedPayloadProtector(keys), clock);
        var receipt = await store.AddAsync(uncertain.Owner, uncertain.Profile, EvidenceCategory.Correspondence, "synthetic-reconciliation-receipt", ct);
        var reconciled = await outbox.ReconcileSyntheticAsync(uncertain.Owner, uncertain.Profile, uncertain.Id, true, receipt!.Value, ct);
        Assert.AreEqual(IntentState.SyntheticConfirmed, reconciled!.State);
        Assert.AreEqual(receipt, reconciled.History[^1].Evidence);
        Assert.AreEqual(5, reconciled.History.Count);
        Assert.AreEqual(IntentState.SyntheticConfirmed, (await outbox.ReserveAsync(uncertain.Owner, uncertain.Profile, uncertain.Id, ct))!.State);
    }
}
