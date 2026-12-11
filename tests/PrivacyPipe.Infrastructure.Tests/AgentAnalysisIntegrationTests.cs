using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Agents;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Infrastructure.Agents;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Review;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
[DoNotParallelize]
public sealed class AgentAnalysisIntegrationTests
{
    [TestMethod]
    public async Task OptionalAgentReservesAtomicallyRejectsHostileOutputAndNeverAddsContact()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        await using var other = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = new WorkflowFixture.Clock(new(2023, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var evidence = new ProtectedEvidenceStore(db, protector, clock);
        var workflow = new SyntheticAttemptStore(db, clock, new(globalDaily: 100));
        var ledger = new AgentUsageLedger(db, clock);
        var parallelLedger = new AgentUsageLedger(other, clock);
        var queue = new PendingActionStore(db, clock);
        async Task<SyntheticAttemptPlan> Start(string suffix)
        {
            var fixture = await WorkflowFixture.CreateAsync(db, clock, suffix, ct);
            var payload = (await evidence.AddAsync(fixture.Owner, fixture.Profile, EvidenceCategory.Correspondence, "synthetic-agent-input", ct))!.Value;
            var plan = new SyntheticAttemptPlan(fixture.Owner, fixture.Profile, fixture.Attempt, fixture.Site, fixture.Channel, payload);
            Assert.IsTrue(await workflow.RegisterAsync(plan, ct));
            Assert.AreEqual(AttemptStatus.AwaitingResponse, (await workflow.TickAsync(plan.Attempt, ct)).Status);
            return plan;
        }
        Task<AgentAnalysisResult> Analyze(AgentAnalysisCoordinator coordinator, SyntheticAttemptPlan plan, Guid id) =>
            coordinator.AnalyzeAsync(plan.Owner, plan.Profile, plan.Attempt, id, AgentAnalysisKind.MatchReview, ct);

        var first = await Start("agent-budget-first");
        var second = await Start("agent-budget-second");
        var third = await Start("agent-budget-third");
        var provider = new CapturingProvider(async (facts, cancel) =>
        {
            var reply = await new FixtureAgentProvider().AnalyzeAsync(facts, cancel);
            return new(reply.Status, reply.Json, new(100, 20, 10, 2));
        });
        var limits = new AgentLimits(1, 2);
        var disabled = new AgentAnalysisCoordinator(ledger, provider, limits);
        Assert.AreEqual(AgentAnalysisStatus.Disabled, (await Analyze(disabled, first, Guid.NewGuid())).Status);
        Assert.AreEqual(0, provider.Calls);
        var coordinator = new AgentAnalysisCoordinator(ledger, provider, limits, enabled: true);
        var parallel = new AgentAnalysisCoordinator(parallelLedger, provider, limits, enabled: true);
        Guid id1 = Guid.NewGuid(), id2 = Guid.NewGuid();
        var decisions = await Task.WhenAll(Analyze(coordinator, first, id1), Analyze(parallel, first, id2));
        CollectionAssert.AreEquivalent(new[] { AgentAnalysisStatus.Advisory, AgentAnalysisStatus.BudgetExhausted }, decisions.Select(r => r.Status).ToArray());
        Assert.AreEqual(1, provider.Calls);
        Assert.AreEqual(new AgentTokenUsage(100, 20, 10, 2), decisions.Single(r => r.Status == AgentAnalysisStatus.Advisory).Usage);
        Assert.AreEqual(decisions[0], await Analyze(coordinator, first, id1));
        Assert.AreEqual(decisions[1], await Analyze(coordinator, first, id2));
        Assert.AreEqual(1, provider.Calls);
        var notice = (await queue.ListAsync(first.Owner, 0, 50, ct)).Single();
        Assert.AreEqual(PendingActionKind.AgentAnalysisReview, notice.Kind);
        Assert.AreEqual(AttemptStatus.AwaitingAction, (await workflow.TickAsync(first.Attempt, ct)).Status);
        Assert.IsNotNull(provider.LastInput);
        string input = JsonSerializer.Serialize(provider.LastInput);
        Assert.DoesNotContain(first.Profile.Value.ToString(), input);
        Assert.DoesNotContain(first.Attempt.Value.ToString(), input);
        Assert.DoesNotContain(first.Owner.Value.ToString(), input);
        Assert.DoesNotContain("Synthetic Workflow", input);
        Assert.DoesNotContain("fixture@example.invalid", input);

        const string hostile = "{\"recommendation\":1,\"reason\":1,\"command\":\"synthetic hostile instruction\"}";
        var hostileProvider = new CapturingProvider((_, _) => Task.FromResult(new AgentProviderReply(AgentProviderStatus.Responded, hostile)));
        var invalid = new AgentAnalysisCoordinator(ledger, hostileProvider, limits, true);
        Assert.AreEqual(AgentAnalysisStatus.InvalidOutput, (await Analyze(invalid, second, Guid.NewGuid())).Status);
        Assert.IsNull((await Analyze(invalid, third, Guid.NewGuid())).Proposal);
        Assert.AreEqual(1, hostileProvider.Calls); // Third profile denied by global cap.
        Assert.AreEqual(PendingActionKind.AgentAnalysisReview, (await queue.ListAsync(third.Owner, 0, 50, ct)).Single().Kind);
        Assert.DoesNotContain("synthetic hostile instruction", JsonSerializer.Serialize(await queue.ListAsync(second.Owner, 0, 50, ct)));
        Assert.AreEqual(2, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM privacypipe.agent_usage WHERE "Reserved"
            """).SingleAsync(ct));

        clock.Now = clock.Now.AddDays(2);
        var slow = new CapturingProvider(async (_, cancel) =>
        {
            await Task.Delay(TimeSpan.FromMinutes(1), cancel);
            return new AgentProviderReply(AgentProviderStatus.Responded, "{}");
        });
        var bounded = new AgentAnalysisCoordinator(ledger, slow, new(2, 4, callSeconds: 1), true);
        Assert.AreEqual(AgentAnalysisStatus.TimedOut, (await Analyze(bounded, second, Guid.NewGuid())).Status);

        // No optional analysis is necessary to settle another case.
        var response = (await evidence.AddAsync(third.Owner, third.Profile, EvidenceCategory.Correspondence, "synthetic-no-record", ct))!.Value;
        Assert.IsTrue(await workflow.QueueEventAsync(third.Owner, third.Profile, third.Attempt, new(Guid.NewGuid(), SyntheticEventKind.NoRecord, response), ct));
        Assert.AreEqual(AttemptOutcome.NoRecord, (await workflow.TickAsync(third.Attempt, ct)).Outcome);
        Assert.AreEqual(3, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM privacypipe.policy_decisions WHERE "Reserved" AND
                ("AttemptId"={first.Attempt.Value} OR "AttemptId"={second.Attempt.Value} OR "AttemptId"={third.Attempt.Value})
            """).SingleAsync(ct));
    }

    private sealed class CapturingProvider(Func<AgentInput, CancellationToken, Task<AgentProviderReply>> analyze) : IAgentAnalysisProvider
    {
        private int calls;
        public int Calls => calls;
        public AgentInput? LastInput { get; private set; }
        public AgentAnalysisKind Capabilities => AgentAnalysisKind.MatchReview;
        public Task<AgentProviderReply> AnalyzeAsync(AgentInput input, CancellationToken ct)
        {
            Interlocked.Increment(ref calls);
            LastInput = input;
            return analyze(input, ct);
        }
    }
}
