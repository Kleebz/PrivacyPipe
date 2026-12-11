using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Tests;

// These tests manipulate the same database-wide simulation controls. Their explicit
// Task.WhenAll races remain concurrent; unrelated test methods must not toggle the global pause.
[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
public sealed class PolicyIntegrationTests
{
    [TestMethod]
    public async Task ReservationsSerializeAcrossProfilesAndRevocationRechecks()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        await using var other = await TestDatabase.OpenVerifiedAsync(ct);
        var clock = new WorkflowFixture.Clock(new(2026, 7, 1, 12, 0, 0, TimeSpan.Zero));
        var first = await WorkflowFixture.CreateAsync(context, clock, "policy-first", ct);
        var second = await WorkflowFixture.CreateAsync(other, clock, "policy-second", ct, new BrokerOrganizationId("workflow-policy-first"));
        var third = await WorkflowFixture.CreateAsync(context, clock, "policy-third", ct);
        int baseline = await context.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM privacypipe.policy_decisions WHERE "Reserved" AND "EvaluatedAt" > {clock.Now.AddDays(-1)}
            """).SingleAsync(ct);
        var limits = new PolicyLimits(1, baseline + 1);
        var journal = new LocalPolicyJournal(context, clock, limits);
        var parallel = new LocalPolicyJournal(other, clock, limits);
        var outcomes = await Task.WhenAll(journal.EvaluateAsync(first, true, ct), parallel.EvaluateAsync(second, true, ct));
        Assert.AreEqual(1, outcomes.Count(decision => decision.EligibleForSimulation));
        Assert.AreEqual(1, outcomes.Count(decision => decision.Reason == PolicyReason.OrganizationLimit));
        Assert.AreEqual(PolicyReason.GlobalLimit, (await journal.EvaluateAsync(third, true, ct)).Reason);
        clock.Now = clock.Now.AddDays(1);
        Assert.AreEqual(PolicyReason.DryRunEligible, (await journal.EvaluateAsync(third, false, ct)).Reason);
        await journal.SetPauseAsync(null, true, ct);
        Assert.AreEqual(PolicyReason.Paused, (await parallel.EvaluateAsync(third, true, ct)).Reason);
        await journal.SetPauseAsync(null, false, ct);
        await journal.SetPauseAsync(new("workflow-policy-third"), true, ct);
        Assert.AreEqual(PolicyReason.Paused, (await parallel.EvaluateAsync(third, true, ct)).Reason);
        await journal.SetPauseAsync(new("workflow-policy-third"), false, ct);
        Assert.AreEqual(PolicyReason.ForbiddenChannel, (await journal.EvaluateAsync(third with { Channel = BrokerChannelKind.Unknown }, true, ct)).Reason);
        Assert.AreEqual(PolicyReason.LiveDisabled, (await journal.EvaluateAsync(third with { DryRun = false }, true, ct)).Reason);

        using var keys = TestProtectionKeys.Create();
        var profiles = new ProfileService(new ProfileRepository(other, new AuthenticatedPayloadProtector(keys), clock), clock);
        await profiles.RevokeAsync(third.Owner, third.Profile, ct);
        Assert.AreEqual(PolicyReason.Unauthorized, (await journal.EvaluateAsync(third, true, ct)).Reason);
        var winner = outcomes[0].EligibleForSimulation ? first : second;
        var loser = outcomes[0].EligibleForSimulation ? second : first;
        Assert.AreEqual(PolicyReason.DuplicateInitial, (await journal.EvaluateAsync(winner, true, ct)).Reason);
        clock.Now = clock.Now.AddDays(30);
        Assert.AreEqual(PolicyReason.NoFreshBasis, (await journal.EvaluateAsync(loser, true, ct)).Reason);
        Assert.IsTrue(await journal.SetAttemptControlsAsync(loser.Owner, loser.Profile, loser.Attempt, new(Stopped: true), ct));
        Assert.IsTrue(await journal.SetAttemptControlsAsync(loser.Owner, loser.Profile, loser.Attempt, new(), ct));
        Assert.AreEqual(PolicyReason.Stopped, (await parallel.EvaluateAsync(loser, true, ct)).Reason);
    }
}
