using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Agents;
using PrivacyPipe.Application.Browser;
using PrivacyPipe.Application.Notifications;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Application.Retention;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Agents;
using PrivacyPipe.Infrastructure.Browser;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Notifications;
using PrivacyPipe.Infrastructure.Outbox;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Retention;
using PrivacyPipe.Infrastructure.Review;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
[DoNotParallelize]
public sealed class ProfileRetentionIntegrationTests
{
    [TestMethod]
    public async Task ConfirmedPurgeErasesScopedDataAndCancelsQueuedWorkWithoutAffectingOtherProfile()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        await using var other = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = new WorkflowFixture.Clock(new(2020, 1, 6, 12, 0, 0, TimeSpan.Zero));
        var owner = new OperatorId(Guid.NewGuid());
        var evidence = new ProtectedEvidenceStore(db, protector, clock);
        var profiles = new ProfileService(new ProfileRepository(db, protector, clock), clock);
        var workflow = new SyntheticAttemptStore(db, clock, new(globalDaily: 100));
        async Task<SyntheticAttemptPlan> Start(string suffix, string reference)
        {
            var fixture = await WorkflowFixture.CreateAsync(db, clock, suffix, ct, assignedOwner: owner, fixtureProtector: protector);
            var payload = (await evidence.AddAsync(owner, fixture.Profile, EvidenceCategory.Correspondence, reference, ct))!.Value;
            var plan = new SyntheticAttemptPlan(owner, fixture.Profile, fixture.Attempt, fixture.Site, fixture.Channel, payload);
            Assert.IsTrue(await workflow.RegisterAsync(plan, ct));
            Assert.AreEqual(AttemptStatus.AwaitingResponse, (await workflow.TickAsync(plan.Attempt, ct)).Status);
            return plan;
        }
        var target = await Start("purge-target", "synthetic-purge-target-reference");
        var retained = await Start("purge-retained", "synthetic-retained-only-reference");
        var metadata = (await profiles.GetMetadataAsync(owner, target.Profile, ct))!;
        var review = new PendingActionStore(db, clock);
        var action = await review.RequestAsync(owner, target.Profile, target.Attempt,
            new(Guid.NewGuid(), PendingActionKind.Paperwork, null, clock.Now.AddHours(2)), ct);
        Assert.IsNotNull(action);
        Assert.AreEqual(AttemptStatus.AwaitingAction, (await workflow.TickAsync(target.Attempt, ct)).Status);
        var browser = new FixtureBrowserTaskStore(db, clock);
        var task = await browser.EnqueueAsync(owner, target.Profile, target.Attempt, Guid.NewGuid(),
            BrowserFixtureScenario.FormPreview, clock.Now.AddHours(1), ct);
        Assert.IsNotNull(task);
        var lease = (await browser.AssignAsync(owner, task.Id, ct))!;
        Assert.IsNotNull(await browser.ClaimAsync(lease, ct));
        var agent = new AgentAnalysisCoordinator(new AgentUsageLedger(db, clock), new FixtureAgentProvider(), new(1, 100), true);
        Assert.AreEqual(AgentAnalysisStatus.Advisory, (await agent.AnalyzeAsync(owner, target.Profile, target.Attempt, Guid.NewGuid(),
            AgentAnalysisKind.MatchReview, ct)).Status);
        var notifications = new FixtureNotificationJournal(db, clock);
        await notifications.ConfigureAsync(owner, new(true, "digest@operator.fixture.invalid", "UTC", new(9, 0), DayOfWeek.Monday), ct);
        await new NotificationCoordinator(notifications, new FixtureEmailNotifier()).RunDueAsync(owner, ct);

        var exports = new ProfileExportService(db, protector, clock);
        Assert.AreEqual(ExportStatus.Denied, (await exports.ExportAsync(new(Guid.NewGuid()), target.Profile, ct)).Status);
        var export = await exports.ExportAsync(owner, target.Profile, ct);
        Assert.AreEqual(ExportStatus.Exported, export.Status);
        Assert.IsNotNull(export.Encrypted);
        Assert.DoesNotContain("synthetic-purge-target-reference", Encoding.UTF8.GetString(export.Encrypted));
        byte[] plain = protector.UnprotectExport(owner, target.Profile, export.ExportId!.Value, export.Encrypted);
        try
        {
            string json = Encoding.UTF8.GetString(plain);
            Assert.Contains("synthetic-purge-target-reference", json);
            Assert.DoesNotContain("synthetic-retained-only-reference", json);
            Assert.DoesNotContain(retained.Profile.Value.ToString(), json);
            using var document = JsonDocument.Parse(plain);
            Assert.AreEqual(1, document.RootElement.GetProperty("Format").GetInt32());
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
        Assert.ThrowsExactly<ProtectedStorageException>(() => protector.UnprotectExport(owner, retained.Profile, export.ExportId.Value, export.Encrypted));

        var purge = new ProfilePurgeService(db, clock);
        Assert.AreEqual(PurgeStatus.Denied, (await purge.PurgeAsync(owner, target.Profile, metadata.Version, false, ct)).Status);
        Assert.AreEqual(PurgeStatus.Denied, (await purge.PurgeAsync(new(Guid.NewGuid()), target.Profile, metadata.Version, true, ct)).Status);
        Assert.AreEqual(PurgeStatus.VersionConflict, (await purge.PurgeAsync(owner, target.Profile, Guid.NewGuid(), true, ct)).Status);
        Assert.IsNotNull(await profiles.GetMetadataAsync(owner, target.Profile, ct));
        var removed = await purge.PurgeAsync(owner, target.Profile, metadata.Version, true, ct);
        Assert.AreEqual(PurgeStatus.Purged, removed.Status);
        Assert.AreEqual(PurgeStatus.AlreadyPurged, (await new ProfilePurgeService(other, clock).PurgeAsync(owner, target.Profile, metadata.Version, true, ct)).Status);
        Assert.IsNull(await profiles.GetMetadataAsync(owner, target.Profile, ct));
        Assert.IsNull(await review.FindAsync(owner, action.Notice.Id, ct));
        Assert.IsNull(await browser.FindAsync(owner, task.Id, ct));
        Assert.IsFalse(await new FixtureBrowserTaskStore(other, clock).CompleteAsync(lease, BrowserFixtureOutcome.PreviewPrepared, ct));
        Assert.AreEqual(AttemptOutcome.Cancelled, (await new SyntheticAttemptStore(other, clock, new()).TickAsync(target.Attempt, ct)).Outcome);
        Assert.AreEqual(AttemptOutcome.Cancelled, (await workflow.CancelAsync(target.Attempt, ct)).Outcome);
        Assert.AreEqual(ExportStatus.Denied, (await exports.ExportAsync(owner, target.Profile, ct)).Status);
        var request = new PolicyRequest(owner, target.Profile, target.Attempt, target.Site, target.Channel, ContactPurpose.InitialRemoval, false);
        Assert.AreEqual(PolicyReason.Unauthorized, (await new LocalOutbox(other, clock, new()).EnqueueAsync(new(request, 0, target.Payload), ct)).Reason);

        var counts = await db.Database.SqlQuery<int>($"""
            SELECT (
                (SELECT count(*) FROM privacypipe.evidence_references WHERE "ProfileId"={target.Profile.Value}) +
                (SELECT count(*) FROM privacypipe.discovery_observations WHERE "ProfileId"={target.Profile.Value}) +
                (SELECT count(*) FROM privacypipe.discovery_runs WHERE "ProfileId"={target.Profile.Value}) +
                (SELECT count(*) FROM privacypipe.cases WHERE "ProfileId"={target.Profile.Value}) +
                (SELECT count(*) FROM privacypipe.attempts WHERE "ProfileId"={target.Profile.Value}) +
                (SELECT count(*) FROM privacypipe.policy_decisions WHERE "ProfileId"={target.Profile.Value}) +
                (SELECT count(*) FROM privacypipe.protected_access_audit WHERE "ProfileId"={target.Profile.Value}) +
                (SELECT count(*) FROM privacypipe.agent_usage WHERE "ProfileId"={target.Profile.Value}) +
                (SELECT count(*) FROM privacypipe.synthetic_attempt_plans WHERE "ProfileId"={target.Profile.Value}) +
                (SELECT count(*) FROM privacypipe.fixture_notification_urgency WHERE "ActionId"={action.Notice.Id})
            )::int AS "Value"
            """).SingleAsync(ct);
        Assert.AreEqual(0, counts);
        var manifest = await purge.ReadManifestAsync(ct);
        Assert.IsTrue(manifest.Markers.Any(m => m.Kind == DeletionMarkerKind.Profile));
        Assert.IsTrue(manifest.Markers.Any(m => m.Kind == DeletionMarkerKind.Attempt));
        string serialized = JsonSerializer.Serialize(manifest);
        Assert.DoesNotContain(target.Profile.Value.ToString(), serialized);
        Assert.DoesNotContain(target.Attempt.Value.ToString(), serialized);
        Assert.DoesNotContain(owner.Value.ToString(), serialized);
        Assert.IsNotNull(await profiles.GetMetadataAsync(owner, retained.Profile, ct));
        Assert.IsNotNull(await evidence.GetAsync(owner, retained.Profile, retained.Payload, ct));
        Assert.AreEqual(AttemptStatus.AwaitingResponse, (await workflow.TickAsync(retained.Attempt, ct)).Status);
    }
}
