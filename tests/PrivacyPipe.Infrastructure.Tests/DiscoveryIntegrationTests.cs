using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Brokers.Fixtures;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
public sealed class DiscoveryIntegrationTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeProvider Clock = new FixedClock(Now);

    [TestMethod]
    public async Task ScopedFindingsAreMinimizedAndRepeatedObservationIsIdempotent()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        CancellationToken ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var profiles = new ProfileService(new ProfileRepository(context, protector, Clock), Clock);
        var registry = new BrokerRegistryService(new BrokerRegistryRepository(context), Clock);
        var owner = new OperatorId(Guid.NewGuid());
        var profile = await ProfileAsync(profiles, owner, ct);
        var site = (await SeedSitesAsync(registry, ct))[0];
        Guid unrelatedId = Guid.NewGuid();
        var match = new ObservedRecord(Guid.NewGuid(),
            new ObservedIdentity("Fixture Discovery Identity", "fixture@example.invalid", "+12025550100"), Now, Now);
        var ambiguous = new ObservedRecord(Guid.NewGuid(), new ObservedIdentity("Fixture Discovery Identity"), Now, Now);
        var unrelated = new ObservedRecord(unrelatedId, new ObservedIdentity("Synthetic Unrelated Record"), Now, Now);
        var adapter = new CountingAdapter(new FixtureBrokerAdapter(new Dictionary<FixtureDiscoveryQuery, AdapterResult<DiscoveryBatch>>
        {
            [new(profile.Id, site.Id)] = AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates([match, ambiguous, unrelated])),
        }));
        var repository = new DiscoveryRepository(context, protector, Clock);
        using var pipeline = new DiscoveryPipeline(registry, profiles, new AdapterCatalog([adapter]), repository, Clock);
        var work = new DiscoveryWorkItem(Guid.NewGuid(), site.Id);
        var first = (await pipeline.RunBatchAsync(owner, profile.Id, [work], ct)).Single();
        Assert.AreEqual(DiscoveryRunStatus.Findings, first.Status);
        Assert.AreEqual(profile.Id, first.ProfileId);
        Assert.AreEqual(site.Id, first.SiteId);
        Assert.AreEqual(1, first.HighCount);
        Assert.AreEqual(1, first.AmbiguousCount);
        var repeat = (await pipeline.RunBatchAsync(owner, profile.Id, [work], ct)).Single();
        Assert.AreEqual(first, repeat);
        Assert.AreEqual(1, adapter.Calls);
        var next = (await pipeline.RunBatchAsync(owner, profile.Id, [work with { RequestId = Guid.NewGuid() }], ct)).Single();
        Assert.AreEqual(DiscoveryRunStatus.Findings, next.Status);
        Assert.AreEqual(2, adapter.Calls);

        // Reusing an immutable observation ID with different derived evidence is an explicit conflict.
        var conflictingAdapter = new FixtureBrokerAdapter(new Dictionary<FixtureDiscoveryQuery, AdapterResult<DiscoveryBatch>>
        {
            [new(profile.Id, site.Id)] = AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates(
                [new ObservedRecord(match.Id, new ObservedIdentity("Fixture Discovery Identity"), Now, Now)])),
        });
        using (var conflictingPipeline = new DiscoveryPipeline(registry, profiles,
            new AdapterCatalog([conflictingAdapter]), repository, Clock))
        {
            var conflictWork = new DiscoveryWorkItem(Guid.NewGuid(), site.Id);
            var conflict = (await conflictingPipeline.RunBatchAsync(owner, profile.Id, [conflictWork], ct)).Single();
            Assert.AreEqual(DiscoveryRunStatus.ObservationConflict, conflict.Status);
            Assert.IsNull(await repository.FindRunAsync(owner, profile.Id, site.Id, conflictWork.RequestId, profile.Version, ct));
        }

        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            SELECT "ObservationId", "ProtectedEvidence" FROM privacypipe.discovery_observations
            WHERE "OwnerId" = @owner AND "ProfileId" = @profile AND "SiteId" = @site
            """;
        AddParameter(command, "owner", owner.Value);
        AddParameter(command, "profile", profile.Id.Value);
        AddParameter(command, "site", site.Id.Value);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var found = new List<Guid>();
        while (await reader.ReadAsync(ct))
        {
            Guid observationId = reader.GetGuid(0);
            found.Add(observationId);
            byte[] encrypted = (byte[])reader.GetValue(1);
            Assert.IsTrue(encrypted.AsSpan().StartsWith("PP01"u8));
            byte[] plaintext = protector.UnprotectDiscovery(owner, profile.Id, site.Id, observationId, profile.Version, encrypted);
            string minimized = Encoding.UTF8.GetString(plaintext);
            Assert.DoesNotContain("Fixture Discovery Identity", minimized);
            Assert.DoesNotContain("Synthetic Unrelated Record", minimized);
            Assert.DoesNotContain("fixture@example.invalid", minimized);
            Assert.IsNotNull(JsonSerializer.Deserialize<DiscoveryFinding>(plaintext));
            Assert.ThrowsExactly<ProtectedStorageException>(() =>
                protector.UnprotectDiscovery(owner, profile.Id, new BrokerSiteId("different-site"), observationId,
                    profile.Version, encrypted));
        }

        CollectionAssert.AreEquivalent(new[] { match.Id, ambiguous.Id }, found.ToArray());
        Assert.DoesNotContain(unrelatedId, found);
        await reader.DisposeAsync();

        var edited = await profiles.ReplaceDetailsAsync(owner, profile.Id, profile.Version,
            new ProfileDetails("Synthetic replacement"), ct);
        Assert.IsNotNull(edited);
        var oldRequest = (await pipeline.RunBatchAsync(owner, profile.Id, [work], ct)).Single();
        Assert.AreEqual(DiscoveryRunStatus.ProfileChanged, oldRequest.Status);
        Assert.AreEqual(2, adapter.Calls);
    }

    [TestMethod]
    public async Task DistinctResultStatesAndDryRunBlockArePreserved()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var profiles = new ProfileService(new ProfileRepository(context, protector, Clock), Clock);
        var registry = new BrokerRegistryService(new BrokerRegistryRepository(context), Clock);
        var owner = new OperatorId(Guid.NewGuid());
        var profile = await ProfileAsync(profiles, owner, ct);
        var sites = await SeedSitesAsync(registry, ct);
        var adapter = new CountingAdapter(new FixtureBrokerAdapter(new Dictionary<FixtureDiscoveryQuery, AdapterResult<DiscoveryBatch>>
        {
            [new(profile.Id, sites[0].Id)] = AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.NoRecord()),
            [new(profile.Id, sites[1].Id)] = AdapterResult<DiscoveryBatch>.HumanActionRequired(),
            [new(profile.Id, sites[2].Id)] = AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates(
                [new ObservedRecord(Guid.NewGuid(), new ObservedIdentity("Synthetic Other"), Now, Now)])),
            [new(profile.Id, sites[3].Id)] = AdapterResult<DiscoveryBatch>.RetryableFailure(),
        }));
        var repository = new DiscoveryRepository(context, protector, Clock);
        using var pipeline = new DiscoveryPipeline(registry, profiles, new AdapterCatalog([adapter]), repository, Clock);
        var items = sites.Select(site => new DiscoveryWorkItem(Guid.NewGuid(), site.Id)).ToArray();
        var results = await pipeline.RunBatchAsync(owner, profile.Id, items, ct);

        CollectionAssert.AreEqual(new[]
        {
            DiscoveryRunStatus.NoRecord, DiscoveryRunStatus.Inaccessible, DiscoveryRunStatus.NoMatchingCandidate,
            DiscoveryRunStatus.RetryableFailure, DiscoveryRunStatus.PermanentFailure,
            DiscoveryRunStatus.Unsupported, DiscoveryRunStatus.DryRunBlocked,
        }, results.Select(result => result.Status).ToArray());
        Assert.AreEqual(5, adapter.Calls); // disabled and non-fictional catalog entries were not called
        Assert.AreEqual(AdapterFailure.MissingFixture, results[4].Failure);
        Assert.AreEqual(0, results.Sum(result => result.HighCount + result.AmbiguousCount));
        var denied = (await pipeline.RunBatchAsync(new OperatorId(Guid.NewGuid()), profile.Id, [items[0]], ct)).Single();
        Assert.AreEqual(DiscoveryRunStatus.ProfileDenied, denied.Status);
        Assert.AreEqual(5, adapter.Calls);
        var withoutScope = await profiles.CreateAsync(owner, AuthorizationKind.Self, ProfileScope.Removal, true,
            new ProfileDetails("Synthetic Scope Denied"), ct);
        var scopeDenied = (await pipeline.RunBatchAsync(owner, withoutScope.Id, [items[0]], ct)).Single();
        Assert.AreEqual(DiscoveryRunStatus.ProfileDenied, scopeDenied.Status);
        Assert.AreEqual(5, adapter.Calls);
    }

    [TestMethod]
    public async Task TimeoutAndRevocationWhileWaitingPreventFindings()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        await using var otherContext = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var profiles = new ProfileService(new ProfileRepository(context, protector, Clock), Clock);
        var otherProfiles = new ProfileService(new ProfileRepository(otherContext, protector, Clock), Clock);
        var registry = new BrokerRegistryService(new BrokerRegistryRepository(context), Clock);
        var owner = new OperatorId(Guid.NewGuid());
        var profile = await ProfileAsync(profiles, owner, ct);
        var site = (await SeedSitesAsync(registry, ct))[0];
        var repository = new DiscoveryRepository(context, protector, Clock);
        var waiting = new GatedAdapter(cooperative: false);
        using (var timed = new DiscoveryPipeline(registry, profiles, new AdapterCatalog([waiting]), repository, Clock,
            TimeSpan.FromMilliseconds(50)))
        {
            var result = (await timed.RunBatchAsync(owner, profile.Id, [new(Guid.NewGuid(), site.Id)], ct)).Single();
            Assert.AreEqual(DiscoveryRunStatus.TimedOut, result.Status);
            var blockedWhileOutstanding = (await timed.RunBatchAsync(owner, profile.Id, [new(Guid.NewGuid(), site.Id)], ct)).Single();
            Assert.AreEqual(DiscoveryRunStatus.RetryableFailure, blockedWhileOutstanding.Status);
            Assert.AreEqual(1, waiting.Calls);
            waiting.Release.TrySetResult(AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.NoRecord()));
            var resumed = (await timed.RunBatchAsync(owner, profile.Id, [new(Guid.NewGuid(), site.Id)], ct)).Single();
            Assert.AreEqual(DiscoveryRunStatus.NoRecord, resumed.Status);
            Assert.AreEqual(2, waiting.Calls);
        }

        var paused = new GatedAdapter();
        using var pipeline = new DiscoveryPipeline(registry, profiles, new AdapterCatalog([paused]), repository, Clock);
        var work = new DiscoveryWorkItem(Guid.NewGuid(), site.Id);
        var running = pipeline.RunBatchAsync(owner, profile.Id, [work], ct);
        await paused.Entered.Task.WaitAsync(ct);
        await otherProfiles.RevokeAsync(owner, profile.Id, ct);
        paused.Release.TrySetResult(AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates(
            [new ObservedRecord(Guid.NewGuid(), new ObservedIdentity("Fixture Discovery Identity", "fixture@example.invalid",
                "+12025550100"), Now, Now)])));
        var denied = (await running).Single();
        Assert.AreEqual(DiscoveryRunStatus.ProfileDenied, denied.Status);
        Assert.IsNull(await repository.FindRunAsync(owner, profile.Id, site.Id, work.RequestId, profile.Version, ct));
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            SELECT count(*) FROM privacypipe.discovery_runs WHERE "RequestId" = @request
            """;
        AddParameter(command, "request", work.RequestId);
        Assert.AreEqual(0L, (long)(await command.ExecuteScalarAsync(ct))!);
    }

    private static Task<ProfileMetadata> ProfileAsync(ProfileService profiles, OperatorId owner, CancellationToken ct) =>
        profiles.CreateAsync(owner, AuthorizationKind.Self, ProfileScope.Discovery, true,
            new ProfileDetails("Fixture Discovery Identity", email: "fixture@example.invalid", phone: "+12025550100"), ct);

    private static async Task<BrokerSite[]> SeedSitesAsync(BrokerRegistryService registry, CancellationToken ct)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var fictional = new RegistryProvenance(RegistrySourceKind.FictionalFixture,
            new Uri("https://registry.fixture.invalid/review"), Now.AddDays(-1));
        // Synthetic data simulates official metadata, but must never be routable by the fixture pipeline.
        var official = new RegistryProvenance(RegistrySourceKind.OfficialPublication,
            new Uri("https://registry.fixture.invalid/simulated-official"), Now.AddDays(-1));
        var org = new BrokerOrganization(new("discovery-org-" + suffix), "Fixture Org", fictional);
        var sites = Enumerable.Range(0, 7).Select(i =>
        {
            var evidence = i == 6 ? official : fictional;
            string host = $"discovery-{i}-{suffix}.fixture.invalid";
            return new BrokerSite(new($"discovery-{i}-{suffix}"), org.Id, new Uri($"https://{host}"), evidence,
                BrokerCapability.ReadOnlyDiscovery, "fixture", "1.0",
                new BrokerPolicyMetadata(new Uri($"https://{host}/policy"), 14, 2, true),
                [new BrokerChannel(BrokerChannelKind.ReadOnlyDiscovery, new Uri($"https://{host}/discovery"), i != 5, evidence)]);
        }).ToArray();
        await registry.ImportReviewedAsync(new RegistryImport([org], sites), ct);
        return sites;
    }

    private static void AddParameter(System.Data.Common.DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CountingAdapter(IFixtureBrokerAdapter inner) : IFixtureBrokerAdapter
    {
        public int Calls { get; private set; }
        public AdapterDescriptor Descriptor => inner.Descriptor;
        public Task<AdapterResult<DiscoveryBatch>> ObserveAsync(BrokerSite site, FixtureDiscoveryQuery query, CancellationToken ct)
        {
            Calls++;
            return inner.ObserveAsync(site, query, ct);
        }

        public Task<AdapterResult<RequestPlan>> PlanAsync(BrokerSite site, RequestPlanQuery query, CancellationToken ct) =>
            throw new InvalidOperationException("Discovery must never request planning.");
    }

    private sealed class GatedAdapter(bool cooperative = true) : IFixtureBrokerAdapter
    {
        public int Calls { get; private set; }
        public AdapterDescriptor Descriptor { get; } = new("fixture", "1.0", BrokerCapability.ReadOnlyDiscovery);
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<AdapterResult<DiscoveryBatch>> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<AdapterResult<DiscoveryBatch>> ObserveAsync(BrokerSite site, FixtureDiscoveryQuery query, CancellationToken ct)
        {
            Calls++;
            Entered.TrySetResult();
            return cooperative ? Release.Task.WaitAsync(ct) : Release.Task;
        }

        public Task<AdapterResult<RequestPlan>> PlanAsync(BrokerSite site, RequestPlanQuery query, CancellationToken ct) =>
            throw new InvalidOperationException("Discovery must never request planning.");
    }
}
