using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Cases;
using PrivacyPipe.Application.Discovery;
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
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
public sealed class CaseIntegrationTests
{
    private static readonly OperatorId Owner = new(new Guid("11111111-0010-4000-8000-000000000001"));
    private static readonly BrokerOrganizationId Organization = new("case-restart-fixture");
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task ConcurrentObservationsDeduplicateAndPreserveHistoryAcrossGenerations()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        await using var other = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = new MutableClock(Now);
        var profiles = new ProfileService(new ProfileRepository(context, protector, clock), clock);
        var profile = await profiles.CreateAsync(Owner, AuthorizationKind.Self, ProfileScope.Discovery | ProfileScope.Removal,
            true, new ProfileDetails("Synthetic Case", email: "fixture@example.invalid", phone: "+12025550100"), ct);
        var registry = new BrokerRegistryService(new BrokerRegistryRepository(context), clock);
        var provenance = new RegistryProvenance(RegistrySourceKind.FictionalFixture,
            new Uri("https://registry.fixture.invalid/cases"), Now.AddDays(-1));
        var sites = Enumerable.Range(1, 2).Select(i => new BrokerSite(new($"case-site-{i}"), Organization,
            new Uri($"https://case-{i}.fixture.invalid"), provenance, BrokerCapability.ReadOnlyDiscovery, "fixture", "1.0",
            new BrokerPolicyMetadata(new Uri($"https://case-{i}.fixture.invalid/policy"), 14, 2, true),
            [new BrokerChannel(BrokerChannelKind.ReadOnlyDiscovery, new Uri($"https://case-{i}.fixture.invalid/discover"), true, provenance)])).ToArray();
        await registry.ImportReviewedAsync(new RegistryImport([new BrokerOrganization(Organization, "Synthetic Case Organization", provenance)], sites), ct);

        async Task<Guid> Observe(BrokerSite site, bool high, DateTimeOffset source)
        {
            Guid id = Guid.NewGuid();
            var record = new ObservedRecord(id, high
                ? new ObservedIdentity("Synthetic Case", "fixture@example.invalid", "+12025550100")
                : new ObservedIdentity("Synthetic Case"), clock.Now, source);
            using var pipeline = new DiscoveryPipeline(registry, profiles,
                new AdapterCatalog([new FixtureBrokerAdapter(new Dictionary<FixtureDiscoveryQuery, AdapterResult<DiscoveryBatch>>
                {
                    [new(profile.Id, site.Id)] = AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates([record])),
                })]), new DiscoveryRepository(context, protector, clock), clock);
            var result = (await pipeline.RunBatchAsync(Owner, profile.Id, [new(Guid.NewGuid(), site.Id)], ct)).Single();
            Assert.AreEqual(high ? DiscoveryRunStatus.Findings : DiscoveryRunStatus.Ambiguous, result.Status);
            return id;
        }

        Guid first = await Observe(sites[0], true, Now);
        Guid second = await Observe(sites[1], true, Now);
        var lifecycle = new CaseLifecycle(context, clock);
        var parallel = new CaseLifecycle(other, clock);
        var attachments = await Task.WhenAll(lifecycle.AttachAsync(Owner, profile.Id, sites[0].Id, first, ct),
            parallel.AttachAsync(Owner, profile.Id, sites[1].Id, second, ct));
        Assert.AreEqual(attachments[0].Case, attachments[1].Case);
        Assert.AreEqual(attachments[0].Attempt, attachments[1].Attempt);
        Assert.IsTrue(attachments.All(result => result.Status == AttachmentStatus.Attached));
        var attempt = attachments[0].Attempt!.Value;
        var view = await lifecycle.FindAsync(Owner, profile.Id, Organization, ct);
        Assert.AreEqual(2, view!.Attempts.Single().ObservationCount);
        Assert.IsNull(await lifecycle.FindAsync(new OperatorId(Guid.NewGuid()), profile.Id, Organization, ct));
        Assert.AreEqual(AttachmentStatus.AlreadyAttached, (await lifecycle.AttachAsync(Owner, profile.Id, sites[0].Id, first, ct)).Status);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            lifecycle.AdvanceAsync(Owner, profile.Id, attempt, 1, AttemptStatus.Prepared, AttemptOutcome.None, null, ct));
        int revision = 1;
        foreach (var status in new[] { AttemptStatus.PolicyChecked, AttemptStatus.Prepared, AttemptStatus.Submitting, AttemptStatus.AwaitingResponse })
        {
            var next = await lifecycle.AdvanceAsync(Owner, profile.Id, attempt, revision++, status, AttemptOutcome.None, null, ct);
            Assert.AreEqual(revision, next!.Revision);
        }

        var evidenceStore = new ProtectedEvidenceStore(context, protector, clock);
        var response = await evidenceStore.AddAsync(Owner, profile.Id, EvidenceCategory.Correspondence, "synthetic-response", ct);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            parallel.AdvanceAsync(Owner, profile.Id, attempt, 1, AttemptStatus.Closed, AttemptOutcome.NoRecord, response, ct));
        var closed = await lifecycle.AdvanceAsync(Owner, profile.Id, attempt, revision++, AttemptStatus.Closed, AttemptOutcome.NoRecord, response, ct);
        Assert.IsFalse(closed!.CountsAsRemoval);
        Assert.AreEqual(VerificationStatus.NotChecked, closed.Verification);
        var verification = await evidenceStore.AddAsync(Owner, profile.Id, EvidenceCategory.Verification, "synthetic-absence", ct);
        var verified = await lifecycle.VerifyAsync(Owner, profile.Id, attempt, revision, VerificationStatus.ObservedAbsent, verification!.Value, ct);
        Assert.AreEqual(AttemptOutcome.NoRecord, verified!.Outcome);

        clock.Now = Now.AddDays(1);
        var cached = await Observe(sites[0], true, Now);
        Assert.AreEqual(AttachmentStatus.Ineligible, (await lifecycle.AttachAsync(Owner, profile.Id, sites[0].Id, cached, ct)).Status);
        var ambiguous = await Observe(sites[0], false, clock.Now);
        Assert.AreEqual(AttachmentStatus.Ineligible, (await lifecycle.AttachAsync(Owner, profile.Id, sites[0].Id, ambiguous, ct)).Status);
        var fresh = await Observe(sites[1], true, clock.Now);
        var reopened = await lifecycle.AttachAsync(Owner, profile.Id, sites[1].Id, fresh, ct);
        Assert.AreEqual(AttachmentStatus.Attached, reopened.Status);
        Assert.AreEqual(attachments[0].Case, reopened.Case);
        Assert.AreNotEqual(attempt, reopened.Attempt);
        await AssertHistoryAsync(context, profile.Id, clock, ct);
    }

    [TestMethod]
    [TestCategory("AfterRestart")]
    public async Task CaseHistorySurvivesRealDatabaseRestart()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        var profile = await context.Database.SqlQuery<Guid>($"""
            SELECT "ProfileId" AS "Value" FROM privacypipe.cases WHERE "OwnerId" = {Owner.Value}
            AND "OrganizationId" = {Organization.Value}
            """).SingleAsync(ct);
        await AssertHistoryAsync(context, new ProfileId(profile), new MutableClock(Now.AddDays(1)), ct);
    }

    private static async Task AssertHistoryAsync(PrivacyPipeDbContext context, ProfileId profile, TimeProvider clock, CancellationToken ct)
    {
        var view = await new CaseLifecycle(context, clock).FindAsync(Owner, profile, Organization, ct);
        Assert.IsNotNull(view);
        Assert.AreEqual(2, view.Attempts.Count);
        var first = view.Attempts[0];
        Assert.AreEqual(1, first.Generation);
        Assert.AreEqual(7, first.History.Count);
        Assert.AreEqual(AttemptOutcome.NoRecord, first.State.Outcome);
        Assert.AreEqual(VerificationStatus.ObservedAbsent, first.State.Verification);
        Assert.IsNotNull(first.History[^1].Evidence);
        Assert.AreEqual(2, first.ObservationCount);
        Assert.AreEqual(2, view.Attempts[1].Generation);
        Assert.AreEqual(AttemptStatus.Created, view.Attempts[1].State.Status);
        Assert.AreEqual(1, view.Attempts[1].ObservationCount);
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
