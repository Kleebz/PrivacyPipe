using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Agents;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Browser;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Application.Maintenance;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Brokers.Fixtures;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Agents;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Browser;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Maintenance;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
[DoNotParallelize]
public sealed class MaintenanceReportIntegrationTests
{
    [TestMethod]
    public async Task RepeatFailuresGroupAndExistingAdvisoryNeverStartsNewAgentCall()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = new WorkflowFixture.Clock(new(2022, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var profiles = new ProfileService(new ProfileRepository(db, protector, clock), clock);
        var fixture = await WorkflowFixture.CreateAsync(db, clock, "maintenance-repeat", ct, fixtureProtector: protector);
        var registry = new BrokerRegistryService(new BrokerRegistryRepository(db), clock);
        async Task Run(AdapterResult<DiscoveryBatch> result)
        {
            using var pipeline = new DiscoveryPipeline(registry, profiles,
                new AdapterCatalog([new FixtureBrokerAdapter(new Dictionary<FixtureDiscoveryQuery, AdapterResult<DiscoveryBatch>>
                {
                    [new(fixture.Profile, fixture.Site)] = result
                })]), new DiscoveryRepository(db, protector, clock), clock);
            await pipeline.RunBatchAsync(fixture.Owner, fixture.Profile, [new(Guid.NewGuid(), fixture.Site)], ct);
        }
        await Run(AdapterResult<DiscoveryBatch>.HumanActionRequired(AdapterFailure.ChangedProcedure));
        clock.Now = clock.Now.AddDays(1);
        await Run(AdapterResult<DiscoveryBatch>.HumanActionRequired(AdapterFailure.ChangedProcedure));
        await Run(AdapterResult<DiscoveryBatch>.RetryableFailure());
        await Run(AdapterResult<DiscoveryBatch>.Unsupported(AdapterFailure.UnsupportedCapability));

        var evidence = new ProtectedEvidenceStore(db, protector, clock);
        var payload = (await evidence.AddAsync(fixture.Owner, fixture.Profile, EvidenceCategory.Correspondence, "synthetic-maintenance-private-reference", ct))!.Value;
        var workflow = new SyntheticAttemptStore(db, clock, new(globalDaily: 100));
        Assert.IsTrue(await workflow.RegisterAsync(new(fixture.Owner, fixture.Profile, fixture.Attempt, fixture.Site, fixture.Channel, payload), ct));
        Assert.AreEqual(AttemptStatus.AwaitingResponse, (await workflow.TickAsync(fixture.Attempt, ct)).Status);
        var browser = new FixtureBrowserTaskStore(db, clock);
        Guid task = Guid.NewGuid();
        Assert.IsNotNull(await browser.EnqueueAsync(fixture.Owner, fixture.Profile, fixture.Attempt,
            task, BrowserFixtureScenario.Challenge, clock.Now.AddHours(1), ct));
        var grant = (await browser.AssignAsync(fixture.Owner, task, ct))!;
        Assert.IsNotNull(await browser.ClaimAsync(grant, ct));
        Assert.IsTrue(await browser.CompleteAsync(grant, BrowserFixtureOutcome.ChallengeDetected, ct));

        var agent = new AgentAnalysisCoordinator(new AgentUsageLedger(db, clock), new FixtureAgentProvider(), new(5, 100), true);
        Assert.AreEqual(AgentAnalysisStatus.Advisory, (await agent.AnalyzeAsync(fixture.Owner, fixture.Profile, fixture.Attempt,
            Guid.NewGuid(), AgentAnalysisKind.ProcedureReview, ct)).Status);
        var reports = new MaintenanceReportService(db, clock);
        var report = await reports.GenerateAsync(fixture.Owner, 30, ct);
        Assert.AreEqual(4, report.Groups.Count);
        Assert.IsFalse(report.Truncated);
        var changed = report.Groups.Single(g => g.Fingerprint.Category == MaintenanceCategory.ChangedProcedure);
        Assert.AreEqual(2, changed.Occurrences);
        Assert.AreEqual(AgentRecommendation.CheckReviewedProcedure, changed.Advisory!.Recommendation);
        Assert.AreEqual(new DateOnly(2022, 1, 1), changed.FirstDay);
        Assert.AreEqual(new DateOnly(2022, 1, 2), changed.LastDay);
        Assert.AreEqual(1, report.Groups.Single(g => g.Fingerprint.Category == MaintenanceCategory.Transient).Occurrences);
        Assert.AreEqual(1, report.Groups.Single(g => g.Fingerprint.Category == MaintenanceCategory.KnownUnsupported).Occurrences);
        Assert.AreEqual(1, report.Groups.Single(g => g.Fingerprint.Category == MaintenanceCategory.AccessRestricted).Occurrences);

        string json = JsonSerializer.Serialize(report);
        Assert.DoesNotContain("Synthetic Workflow", json);
        Assert.DoesNotContain("fixture@example.invalid", json);
        Assert.DoesNotContain("synthetic-maintenance-private-reference", json);
        Assert.DoesNotContain(fixture.Profile.Value.ToString(), json);
        Assert.DoesNotContain(fixture.Attempt.Value.ToString(), json);
        Assert.AreEqual(json, JsonSerializer.Serialize(await reports.GenerateAsync(fixture.Owner, 30, ct)));
        Assert.AreEqual(1, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM privacypipe.agent_usage WHERE "OwnerId"={fixture.Owner.Value} AND "Reserved"
            """).SingleAsync(ct));

        var issue = new Uri("https://community.fixture.invalid/issues/123");
        var known = new MaintenanceReportService(db, clock, new KnownIssueCatalog([new(changed.Fingerprint.Key, issue)]));
        var configured = (await known.GenerateAsync(fixture.Owner, 30, ct)).Groups.Single(g => g.Fingerprint == changed.Fingerprint);
        Assert.AreEqual(issue, configured.KnownIssue);
        Assert.IsNull(configured.Advisory);
        Assert.IsEmpty((await reports.GenerateAsync(new(Guid.NewGuid()), 30, ct)).Groups);
        await profiles.RevokeAsync(fixture.Owner, fixture.Profile, ct);
        Assert.IsEmpty((await reports.GenerateAsync(fixture.Owner, 30, ct)).Groups);
    }
}
