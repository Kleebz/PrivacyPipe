using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Application.Monitoring;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Brokers.Fixtures;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Monitoring;
using PrivacyPipe.Infrastructure.Paperwork;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Review;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
[DoNotParallelize]
public sealed class MonitoringIntegrationTests
{
    [TestMethod]
    public async Task ClaimsAreScopedDurableAndFreshnessGated()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        await using var other = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var clock = new WorkflowFixture.Clock(new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero));
        var protector = new AuthenticatedPayloadProtector(keys);
        var profiles = new ProfileService(new ProfileRepository(db, protector, clock), clock);
        var owner = new OperatorId(Guid.NewGuid());
        var profile = await profiles.CreateAsync(owner, AuthorizationKind.Self,
            ProfileScope.Discovery | ProfileScope.Removal | ProfileScope.Monitoring, true,
            new ProfileDetails("Synthetic Monitoring", email: "fixture@example.invalid", phone: "+12025550100"), ct);
        var registry = new BrokerRegistryService(new BrokerRegistryRepository(db), clock);
        var provenance = new RegistryProvenance(RegistrySourceKind.FictionalFixture, new Uri("https://registry.fixture.invalid/monitoring"), clock.Now);
        var org = new BrokerOrganization(new("monitoring-fixture"), "Synthetic Monitoring", provenance);
        var site = new BrokerSite(new("monitoring-fixture"), org.Id, new Uri("https://monitoring.fixture.invalid"), provenance,
            BrokerCapability.ReadOnlyDiscovery, "fixture", "1.0",
            new BrokerPolicyMetadata(new Uri("https://monitoring.fixture.invalid/policy"), 3, 0, true),
            [new(BrokerChannelKind.ReadOnlyDiscovery, new Uri("https://monitoring.fixture.invalid/discovery"), true, provenance)]);
        await registry.ImportReviewedAsync(new RegistryImport([org], [site]), ct);

        var store = new FixtureScanStore(db, clock);
        var second = new FixtureScanStore(other, clock);
        var schedule = await store.RegisterAsync(owner, profile.Id, site.Id, 1, ct);
        Assert.AreEqual(3, schedule!.MinimumScanDays);
        var stranger = new OperatorId(Guid.NewGuid());
        Assert.IsNull(await store.FindAsync(stranger, profile.Id, site.Id, ct));
        Assert.AreEqual(ScanClaimStatus.Denied, (await store.ClaimDueAsync(stranger, profile.Id, site.Id, ct)).Status);
        var claims = await Task.WhenAll(store.ClaimDueAsync(owner, profile.Id, site.Id, ct),
            second.ClaimDueAsync(owner, profile.Id, site.Id, ct));
        CollectionAssert.AreEquivalent(new[] { ScanClaimStatus.Claimed, ScanClaimStatus.AlreadyPending }, claims.Select(c => c.Status).ToArray());
        var request = claims[0].Schedule!.PendingRequest!.Value;
        Assert.AreEqual(request, claims[1].Schedule!.PendingRequest);
        Assert.AreEqual(ScanCompletionStatus.MissingRun, (await store.CompleteAsync(owner, profile.Id, site.Id, request, ct)).Status);

        async Task Run(Guid id, AdapterResult<DiscoveryBatch> result)
        {
            using var pipeline = new DiscoveryPipeline(registry, profiles, new AdapterCatalog([new FixtureBrokerAdapter(
                new Dictionary<FixtureDiscoveryQuery, AdapterResult<DiscoveryBatch>> { [new(profile.Id, site.Id)] = result })]),
                new DiscoveryRepository(db, protector, clock), clock);
            await pipeline.RunBatchAsync(owner, profile.Id, [new(id, site.Id)], ct);
        }
        AdapterResult<DiscoveryBatch> High(DateTimeOffset source) => AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates(
            [new(Guid.NewGuid(), new("Synthetic Monitoring", "fixture@example.invalid", "+12025550100"), clock.Now, source)]));
        await Run(request, High(clock.Now));
        var journal = new LocalPolicyJournal(db, clock, new());
        await journal.SetPauseAsync(org.Id, true, ct);
        Assert.AreEqual(ScanCompletionStatus.Paused, (await store.CompleteAsync(owner, profile.Id, site.Id, request, ct)).Status);
        await journal.SetPauseAsync(org.Id, false, ct);
        var completion = await store.CompleteAsync(owner, profile.Id, site.Id, request, ct);
        Assert.AreEqual(1, completion.Attached);
        Assert.AreEqual(ScanCompletionStatus.AlreadyCompleted, (await second.CompleteAsync(owner, profile.Id, site.Id, request, ct)).Status);
        Assert.AreEqual(ScanClaimStatus.NotDue, (await store.ClaimDueAsync(owner, profile.Id, site.Id, ct)).Status);
        var lifecycle = new CaseLifecycle(db, clock);
        var view = await lifecycle.FindAsync(owner, profile.Id, org.Id, ct);
        Assert.AreEqual(1, view!.Attempts.Count);
        var attempt = view.Attempts[0].Id;

        async Task<ScanScheduleView> Next(AdapterResult<DiscoveryBatch> result)
        {
            var claim = await store.ClaimDueAsync(owner, profile.Id, site.Id, ct);
            Assert.AreEqual(ScanClaimStatus.Claimed, claim.Status);
            var id = claim.Schedule!.PendingRequest!.Value;
            await Run(id, result);
            var done = await store.CompleteAsync(owner, profile.Id, site.Id, id, ct);
            Assert.AreEqual(ScanCompletionStatus.Completed, done.Status);
            return done.Schedule!;
        }

        clock.Now = completion.Schedule!.NextDueAt;
        schedule = await Next(High(clock.Now));
        view = await lifecycle.FindAsync(owner, profile.Id, org.Id, ct);
        Assert.AreEqual(2, view!.Attempts.Single().ObservationCount);
        int revision = 1;
        foreach (var status in new[] { AttemptStatus.PolicyChecked, AttemptStatus.Prepared, AttemptStatus.Submitting, AttemptStatus.AwaitingResponse })
            await lifecycle.AdvanceAsync(owner, profile.Id, attempt, revision++, status, AttemptOutcome.None, null, ct);
        var evidence = new ProtectedEvidenceStore(db, protector, clock);
        var response = await evidence.AddAsync(owner, profile.Id, EvidenceCategory.Correspondence, "synthetic-response", ct);
        await lifecycle.AdvanceAsync(owner, profile.Id, attempt, revision++, AttemptStatus.Closed, AttemptOutcome.Removed, response, ct);
        var verificationDue = await store.ClaimDueAsync(owner, profile.Id, site.Id, ct);
        Assert.AreEqual(ScanClaimStatus.NotDue, verificationDue.Status);
        Assert.AreEqual(ScanCadence.Verification, verificationDue.Schedule!.Cadence);
        Assert.IsTrue(verificationDue.Schedule.NextDueAt >= clock.Now.AddDays(14));
        clock.Now = verificationDue.Schedule.NextDueAt.AddDays(-1);
        var proof = await evidence.AddAsync(owner, profile.Id, EvidenceCategory.Verification, "synthetic-absence", ct);
        await lifecycle.VerifyAsync(owner, profile.Id, attempt, revision, VerificationStatus.ObservedAbsent, proof!.Value, ct);
        var stale = clock.Now;
        clock.Now = verificationDue.Schedule.NextDueAt;
        schedule = await Next(High(stale));
        Assert.AreEqual(1, (await lifecycle.FindAsync(owner, profile.Id, org.Id, ct))!.Attempts.Count);

        for (var count = 1; count <= 3; count++)
        {
            clock.Now = schedule.NextDueAt;
            schedule = await Next(AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.NoRecord()));
            Assert.AreEqual(count, schedule.AbsenceStreak);
            Assert.AreEqual(count == 1 ? ScanCadence.Regular : ScanCadence.ConsistentlyAbsent, schedule.Cadence);
        }
        clock.Now = schedule.NextDueAt;
        schedule = await Next(AdapterResult<DiscoveryBatch>.RetryableFailure());
        Assert.AreEqual(0, schedule.AbsenceStreak);
        Assert.AreEqual(DiscoveryRunStatus.RetryableFailure, schedule.LastOutcome);
        var recurrences = new RecurrenceJournal(db);
        Assert.AreEqual(0, (await recurrences.FindAsync(owner, profile.Id, org.Id, ct))!.Count);
        for (var count = 1; count <= 3; count++)
        {
            clock.Now = schedule.NextDueAt;
            var candidate = High(clock.Now);
            schedule = await Next(candidate);
            var repeated = await recurrences.FindAsync(owner, profile.Id, org.Id, ct);
            Assert.AreEqual(count, repeated!.Count);
            Assert.AreEqual((RecurrenceFlag)count, repeated.Flag);
            Assert.AreEqual(proof!.Value, repeated.Incidents[^1].PriorAbsence);
            Assert.AreEqual(count == 1 ? ScanCadence.FirstRecurrence : ScanCadence.RepeatedRecurrence, schedule.Cadence);
            Assert.AreEqual(PrivacyPipe.Application.Cases.AttachmentStatus.AlreadyAttached,
                (await lifecycle.AttachAsync(owner, profile.Id, site.Id, candidate.Value!.Observations[0].Id, ct)).Status);
            Assert.AreEqual(count, (await recurrences.FindAsync(owner, profile.Id, org.Id, ct))!.Count);
            attempt = repeated.Incidents[^1].Attempt;
            revision = 1;
            foreach (var step in new[] { AttemptStatus.PolicyChecked, AttemptStatus.Prepared, AttemptStatus.Submitting, AttemptStatus.AwaitingResponse })
                await lifecycle.AdvanceAsync(owner, profile.Id, attempt, revision++, step, AttemptOutcome.None, null, ct);
            response = await evidence.AddAsync(owner, profile.Id, EvidenceCategory.Correspondence, "synthetic-response", ct);
            await lifecycle.AdvanceAsync(owner, profile.Id, attempt, revision++, AttemptStatus.Closed, AttemptOutcome.Removed, response, ct);
            clock.Now = clock.Now.AddDays(1);
            var notVerified = High(clock.Now);
            await Run(Guid.NewGuid(), notVerified);
            Assert.AreEqual(PrivacyPipe.Application.Cases.AttachmentStatus.Ineligible,
                (await lifecycle.AttachAsync(owner, profile.Id, site.Id, notVerified.Value!.Observations[0].Id, ct)).Status);
            Assert.AreEqual(count, (await recurrences.FindAsync(owner, profile.Id, org.Id, ct))!.Count);
            proof = await evidence.AddAsync(owner, profile.Id, EvidenceCategory.Verification, "synthetic-absence", ct);
            await lifecycle.VerifyAsync(owner, profile.Id, attempt, revision, VerificationStatus.ObservedAbsent, proof!.Value, ct);
        }
        Assert.IsNull(await recurrences.FindAsync(stranger, profile.Id, org.Id, ct));
        var drafts = new PaperworkService(new PendingActionStore(db, clock), profiles, recurrences, clock);
        var escalation = await drafts.EscalationAsync(owner, profile.Id, org.Id, ct);
        Assert.IsNotNull(escalation);
        Assert.AreEqual(3, escalation.IncidentCount);
        Assert.AreEqual(3, escalation.Evidence.Count);
        Assert.Contains("No complaint", escalation.ReviewNote);
        Assert.IsNull(await drafts.EscalationAsync(stranger, profile.Id, org.Id, ct));
        Assert.AreEqual(RecurrenceFlag.IncreasedMonitoring,
            (await new RecurrenceJournal(other, new(4, 5)).FindAsync(owner, profile.Id, org.Id, ct))!.Flag);
        var reservations = await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*)::int AS "Value" FROM privacypipe.policy_decisions WHERE "ProfileId"={profile.Id.Value} AND "Reserved"
            """).SingleAsync(ct);
        Assert.AreEqual(0, reservations);
        await profiles.RevokeAsync(owner, profile.Id, ct);
        Assert.IsNull(await recurrences.FindAsync(owner, profile.Id, org.Id, ct));
        Assert.IsNull(await second.FindAsync(owner, profile.Id, site.Id, ct));
        Assert.AreEqual(ScanClaimStatus.Denied, (await second.ClaimDueAsync(owner, profile.Id, site.Id, ct)).Status);
    }
}
