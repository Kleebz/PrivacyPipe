using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Api.Profiles;
using PrivacyPipe.Application.Paperwork;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Review;
using PrivacyPipe.Infrastructure.Tests;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Api.Tests;

[TestClass]
[TestCategory("Integration")]
[DoNotParallelize]
public sealed class ApiIntegrationTests
{
    [TestMethod]
    public async Task LocalApiAuthenticatesScopesRevokesAndDoesNotExposeCredentials()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        CancellationToken ct = timeout.Token;
        await using var host = await ApiFixture.StartAsync(ct);
        using var anon = host.Client();
        using var operatorClient = host.Client(host.Secrets.OperatorToken);
        using var serviceClient = host.Client(host.Secrets.ServiceToken);
        using var invalid = host.Client(new string('0', 64));

        await ExpectAsync(anon.GetAsync("/api/status", ct), HttpStatusCode.Unauthorized);
        await ExpectAsync(invalid.GetAsync("/api/profiles", ct), HttpStatusCode.Unauthorized);
        await ExpectAsync(anon.GetAsync("/openapi/v1.json", ct), HttpStatusCode.Unauthorized);
        await ExpectAsync(serviceClient.GetAsync("/openapi/v1.json", ct), HttpStatusCode.Forbidden);
        await ExpectAsync(serviceClient.GetAsync("/api/profiles", ct), HttpStatusCode.Forbidden);
        await ExpectAsync(serviceClient.GetAsync("/api/maintenance", ct), HttpStatusCode.Forbidden);
        await ExpectAsync(operatorClient.GetAsync("/api/maintenance?days=30", ct), HttpStatusCode.OK);
        await ExpectAsync(serviceClient.GetAsync("/api/ops", ct), HttpStatusCode.Forbidden);
        using (var ops = await operatorClient.GetAsync("/api/ops", ct))
        {
            Assert.AreEqual(HttpStatusCode.OK, ops.StatusCode);
            var state = await ops.Content.ReadFromJsonAsync<PrivacyPipe.Infrastructure.Recovery.LocalOpsStatus>(cancellationToken: ct);
            Assert.IsTrue(state!.DatabaseReachable);
            Assert.IsFalse(state.OutboundEnabled);
            Assert.IsTrue(state.Workers.Any(worker => worker.Observation == PrivacyPipe.Infrastructure.Recovery.WorkerObservation.NotObserved));
        }
        using (var status = await serviceClient.GetAsync("/api/status", ct))
        {
            Assert.AreEqual(HttpStatusCode.OK, status.StatusCode);
            var body = await status.Content.ReadFromJsonAsync<ApiStatus>(cancellationToken: ct);
            Assert.IsNotNull(body);
            Assert.IsTrue(body.DryRun);
            Assert.IsFalse(body.OutboundEnabled);
        }

        const string fixtureName = "Synthetic API Identity";
        var input = new CreateProfileRequest
        {
            Kind = AuthorizationKind.AuthorizedPerson,
            Scope = ProfileScope.Discovery,
            AuthorizationConfirmed = true,
            Details = new ProfileDetailsRequest { FullName = fixtureName },
        };
        await ExpectAsync(serviceClient.PostAsJsonAsync("/api/profiles", input, ct), HttpStatusCode.Forbidden);

        var unconfirmed = new CreateProfileRequest
        {
            Kind = AuthorizationKind.AuthorizedPerson,
            Scope = ProfileScope.Discovery,
            AuthorizationConfirmed = false,
            Details = new ProfileDetailsRequest { FullName = fixtureName },
        };
        using (var rejected = await operatorClient.PostAsJsonAsync("/api/profiles", unconfirmed, ct))
        {
            Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.DoesNotContain(fixtureName, await rejected.Content.ReadAsStringAsync(ct));
            Assert.AreEqual("application/problem+json", rejected.Content.Headers.ContentType?.MediaType);
        }

        ProfileMetadataResponse profile;
        using (var created = await operatorClient.PostAsJsonAsync("/api/profiles", input, ct))
        {
            Assert.AreEqual(HttpStatusCode.Created, created.StatusCode);
            profile = (await created.Content.ReadFromJsonAsync<ProfileMetadataResponse>(cancellationToken: ct))!;
            Assert.AreNotEqual(Guid.Empty, profile.Id);
        }

        string route = $"/api/profiles/{profile.Id}";
        await ExpectAsync(operatorClient.GetAsync(route + "/authorization?scope=Discovery", ct), HttpStatusCode.NoContent);
        await ExpectAsync(operatorClient.GetAsync(route + "/authorization?scope=Removal", ct), HttpStatusCode.Forbidden);
        await ExpectAsync(operatorClient.GetAsync(route + "/authorization?scope=128", ct), HttpStatusCode.BadRequest);
        await ExpectAsync(serviceClient.GetAsync(route, ct), HttpStatusCode.Forbidden);

        using (var details = await operatorClient.GetAsync(route, ct))
        {
            Assert.AreEqual(HttpStatusCode.OK, details.StatusCode);
            Assert.IsTrue(details.Headers.CacheControl?.NoStore);
            Assert.Contains(fixtureName, await details.Content.ReadAsStringAsync(ct));
        }

        await using (var otherHost = await ApiFixture.StartAsync(ct))
        using (var otherOperator = otherHost.Client(otherHost.Secrets.OperatorToken))
        {
            await ExpectAsync(otherOperator.GetAsync(route, ct), HttpStatusCode.NotFound);
            await ExpectAsync(otherOperator.DeleteAsync(route, ct), HttpStatusCode.NotFound);
            var listed = await otherOperator.GetFromJsonAsync<ProfileMetadataResponse[]>("/api/profiles", ct);
            Assert.IsNotNull(listed);
            Assert.IsEmpty(listed);
        }

        var update = new ReplaceProfileRequest
        {
            Version = profile.Version,
            Details = new ProfileDetailsRequest { FullName = "Synthetic API Edited" },
        };
        await ExpectAsync(operatorClient.PutAsJsonAsync(route, update, ct), HttpStatusCode.OK);
        await ExpectAsync(operatorClient.PutAsJsonAsync(route, update, ct), HttpStatusCode.Conflict);
        await ExpectAsync(operatorClient.DeleteAsync(route, ct), HttpStatusCode.OK);
        await ExpectAsync(operatorClient.GetAsync(route + "/authorization?scope=Discovery", ct), HttpStatusCode.Forbidden);
        await ExpectAsync(operatorClient.GetAsync(route, ct), HttpStatusCode.NotFound);
        await ExpectAsync(operatorClient.PutAsJsonAsync(route, update, ct), HttpStatusCode.NotFound);

        using (var response = await operatorClient.GetAsync("/openapi/v1.json", ct))
        {
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            string json = await response.Content.ReadAsStringAsync(ct);
            Assert.Contains("Bearer", json);
            Assert.Contains("/api/profiles", json);
            Assert.DoesNotContain(host.Secrets.OperatorToken, json);
            Assert.DoesNotContain(host.Secrets.ServiceToken, json);
            Assert.DoesNotContain(host.Secrets.Settings["PRIVACYPIPE_OPERATOR_TOKEN_FILE"]!, json);
            Assert.DoesNotContain(fixtureName, json);
        }

        using (var invalidHostRequest = new HttpRequestMessage(HttpMethod.Get, "/api/status"))
        {
            invalidHostRequest.Headers.Host = "untrusted.example.invalid";
            await ExpectAsync(operatorClient.SendAsync(invalidHostRequest, ct), HttpStatusCode.Forbidden);
        }

        string captured = string.Join('\n', host.Logs);
        Assert.DoesNotContain(host.Secrets.OperatorToken, captured);
        Assert.DoesNotContain(host.Secrets.ServiceToken, captured);
        Assert.DoesNotContain(fixtureName, captured);
        Assert.DoesNotContain("Synthetic API Edited", captured);
    }

    [TestMethod]
    public async Task PendingActionReviewIsOperatorScopedAndEvidenceIsExplicit()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var host = await ApiFixture.StartAsync(ct);
        await using var otherHost = await ApiFixture.StartAsync(ct);
        using var op = host.Client(host.Secrets.OperatorToken);
        using var service = host.Client(host.Secrets.ServiceToken);
        using var other = otherHost.Client(otherHost.Secrets.OperatorToken);
        using var anonymous = host.Client();
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        var clock = TimeProvider.System;
        using var keys = ProtectionKeyRing.LoadFromDirectory(host.Secrets.Settings["PRIVACYPIPE_KEY_DIRECTORY"], "1");
        var protector = new AuthenticatedPayloadProtector(keys);
        var evidence = new ProtectedEvidenceStore(db, protector, clock);
        // Keep the synthetic reservation on its own earlier test calendar so the restart suite's
        // deliberately conservative global contact window is not polluted by this API test.
        var fixtureClock = new WorkflowFixture.Clock(new(2025, 2, 1, 12, 0, 0, TimeSpan.Zero));
        var fixture = await WorkflowFixture.CreateAsync(db, fixtureClock, "review-api", ct, assignedOwner: new(host.Secrets.OperatorId), fixtureProtector: protector);
        var payload = (await evidence.AddAsync(fixture.Owner, fixture.Profile, EvidenceCategory.Correspondence, "synthetic-api-payload", ct))!.Value;
        var document = (await evidence.AddAsync(fixture.Owner, fixture.Profile, EvidenceCategory.Verification, "synthetic-api-private-reference", ct))!.Value;
        var initialStore = new SyntheticAttemptStore(db, fixtureClock, new(globalDaily: 100));
        Assert.IsTrue(await initialStore.RegisterAsync(new(fixture.Owner, fixture.Profile, fixture.Attempt, fixture.Site, fixture.Channel, payload), ct));
        Assert.AreEqual(AttemptStatus.AwaitingResponse, (await initialStore.TickAsync(fixture.Attempt, ct)).Status);
        var store = new SyntheticAttemptStore(db, clock, new());
        var pending = await new PendingActionStore(db, clock).RequestAsync(fixture.Owner, fixture.Profile, fixture.Attempt,
            new(Guid.NewGuid(), PendingActionKind.SensitiveDocument, document, clock.GetUtcNow().AddDays(1)), ct);
        Assert.IsNotNull(pending);
        Assert.AreEqual(AttemptStatus.AwaitingAction, (await store.TickAsync(fixture.Attempt, ct)).Status);
        const string path = "/api/pending-actions";
        string route = $"{path}/{pending.Notice.Id}";
        var approval = new PendingActionResolution(1, ReviewDecision.Approve, document, pending.Destination);
        await ExpectAsync(anonymous.GetAsync(path, ct), HttpStatusCode.Unauthorized);
        await ExpectAsync(service.GetAsync(path, ct), HttpStatusCode.Forbidden);
        await ExpectAsync(service.GetAsync(route + "/evidence", ct), HttpStatusCode.Forbidden);
        await ExpectAsync(service.GetAsync(route + "/draft", ct), HttpStatusCode.Forbidden);
        await ExpectAsync(service.PostAsJsonAsync(route + "/resolve", approval, ct), HttpStatusCode.Forbidden);
        await ExpectAsync(other.GetAsync(route, ct), HttpStatusCode.NotFound);
        await ExpectAsync(other.GetAsync(route + "/evidence", ct), HttpStatusCode.NotFound);
        await ExpectAsync(other.GetAsync(route + "/draft", ct), HttpStatusCode.NotFound);
        await ExpectAsync(other.PostAsJsonAsync(route + "/resolve", approval, ct), HttpStatusCode.NotFound);
        Assert.IsEmpty((await other.GetFromJsonAsync<PendingActionNotice[]>(path, ct))!);
        using (var list = await op.GetAsync(path, ct))
        {
            Assert.AreEqual(HttpStatusCode.OK, list.StatusCode);
            Assert.IsTrue(list.Headers.CacheControl?.NoStore);
            string json = await list.Content.ReadAsStringAsync(ct);
            Assert.DoesNotContain("synthetic-api-private-reference", json);
            Assert.DoesNotContain(pending.Destination, json);
            Assert.DoesNotContain(document.Value.ToString(), json);
        }
        using (var draft = await op.GetAsync(route + "/draft", ct))
        {
            Assert.AreEqual(HttpStatusCode.OK, draft.StatusCode);
            var json = await draft.Content.ReadAsStringAsync(ct);
            Assert.DoesNotContain("Synthetic Workflow", json);
            Assert.DoesNotContain("fixture@example.invalid", json);
            Assert.DoesNotContain("synthetic-api-private-reference", json);
        }
        var detail = await op.GetFromJsonAsync<PendingActionDetail>(route, ct);
        Assert.AreEqual(document, detail!.Evidence);
        using (var reference = await op.GetAsync(route + "/evidence", ct))
        {
            Assert.AreEqual(HttpStatusCode.OK, reference.StatusCode);
            Assert.IsTrue(reference.Headers.CacheControl?.NoStore);
            Assert.Contains("synthetic-api-private-reference", await reference.Content.ReadAsStringAsync(ct));
        }
        await ExpectAsync(op.PostAsJsonAsync(route + "/resolve", new PendingActionResolution(1, ReviewDecision.Approve), ct), HttpStatusCode.Conflict);
        using (var accepted = await op.PostAsJsonAsync(route + "/resolve", approval, ct))
        {
            Assert.AreEqual(HttpStatusCode.OK, accepted.StatusCode);
            Assert.AreEqual(fixture.Attempt, (await accepted.Content.ReadFromJsonAsync<ReviewResolution>(cancellationToken: ct))!.WakeAttempt);
        }
        await ExpectAsync(op.PostAsJsonAsync(route + "/resolve", approval, ct), HttpStatusCode.Conflict);
        await ExpectAsync(op.DeleteAsync($"/api/profiles/{fixture.Profile.Value}", ct), HttpStatusCode.OK);
        await ExpectAsync(op.GetAsync(route + "/evidence", ct), HttpStatusCode.NotFound);
        await ExpectAsync(op.GetAsync(route, ct), HttpStatusCode.NotFound);
        Assert.AreEqual(AttemptOutcome.Cancelled, (await store.TickAsync(fixture.Attempt, ct)).Outcome);
        string captured = string.Join('\n', host.Logs);
        Assert.DoesNotContain("synthetic-api-private-reference", captured);
        Assert.DoesNotContain(pending.Destination, captured);
        Assert.DoesNotContain(host.Secrets.OperatorToken, captured);
    }

    [TestMethod]
    public async Task DashboardCountsClaimedAndVerifiedSeparatelyAndEnforcesOwnerScope()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var host = await ApiFixture.StartAsync(ct);
        await using var otherHost = await ApiFixture.StartAsync(ct);
        using var op = host.Client(host.Secrets.OperatorToken);
        using var service = host.Client(host.Secrets.ServiceToken);
        using var other = otherHost.Client(otherHost.Secrets.OperatorToken);
        using var anon = host.Client();
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = ProtectionKeyRing.LoadFromDirectory(host.Secrets.Settings["PRIVACYPIPE_KEY_DIRECTORY"], "1");
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = new WorkflowFixture.Clock(new(2019, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var owner = new OperatorId(host.Secrets.OperatorId);
        var lifecycle = new PrivacyPipe.Infrastructure.Cases.CaseLifecycle(db, clock);
        var evidence = new ProtectedEvidenceStore(db, protector, clock);
        var cases = new List<Guid>();
        for (int index = 0; index < 3; index++)
        {
            var fixture = await WorkflowFixture.CreateAsync(db, clock, $"dashboard-{index}", ct, assignedOwner: owner, fixtureProtector: protector);
            int revision = 1;
            foreach (var status in new[] { AttemptStatus.PolicyChecked, AttemptStatus.Prepared, AttemptStatus.Submitting, AttemptStatus.AwaitingResponse })
                await lifecycle.AdvanceAsync(owner, fixture.Profile, fixture.Attempt, revision++, status, AttemptOutcome.None, null, ct);
            var proof = (await evidence.AddAsync(owner, fixture.Profile, EvidenceCategory.Correspondence, "synthetic-dashboard-secret-reference", ct))!.Value;
            await lifecycle.AdvanceAsync(owner, fixture.Profile, fixture.Attempt, revision++, AttemptStatus.Closed,
                index == 2 ? AttemptOutcome.NoRecord : AttemptOutcome.Removed, proof, ct);
            if (index == 0)
            {
                var verified = (await evidence.AddAsync(owner, fixture.Profile, EvidenceCategory.Verification, "synthetic-absence", ct))!.Value;
                await lifecycle.VerifyAsync(owner, fixture.Profile, fixture.Attempt, revision, VerificationStatus.ObservedAbsent, verified, ct);
            }
            var view = await lifecycle.FindAsync(owner, fixture.Profile, new($"workflow-dashboard-{index}"), ct);
            cases.Add(view!.Id.Value);
        }
        await ExpectAsync(anon.GetAsync("/api/dashboard", ct), HttpStatusCode.Unauthorized);
        await ExpectAsync(service.GetAsync("/api/dashboard", ct), HttpStatusCode.Forbidden);
        var overview = await op.GetFromJsonAsync<PrivacyPipe.Application.Dashboard.DashboardOverview>("/api/dashboard", ct);
        Assert.IsNotNull(overview);
        Assert.AreEqual(3, overview.Counts.Profiles);
        Assert.AreEqual(3, overview.Counts.Cases);
        Assert.AreEqual(1, overview.Counts.ClaimedOnlyRemovals);
        Assert.AreEqual(1, overview.Counts.VerifiedRemovals);
        Assert.AreEqual(1, overview.Counts.NoRecord);
        Assert.AreEqual(0, overview.Counts.OpenAttempts);
        var foreign = await other.GetFromJsonAsync<PrivacyPipe.Application.Dashboard.DashboardOverview>("/api/dashboard", ct);
        Assert.AreEqual(0, foreign!.Counts.Profiles);
        Assert.IsEmpty(foreign.Cases);
        string route = $"/api/dashboard/cases/{cases[0]}";
        await ExpectAsync(other.GetAsync(route, ct), HttpStatusCode.NotFound);
        await ExpectAsync(service.GetAsync(route, ct), HttpStatusCode.Forbidden);
        var history = await op.GetFromJsonAsync<PrivacyPipe.Application.Dashboard.DashboardCaseHistory>(route, ct);
        Assert.IsTrue(history!.Attempts.Single().VerificationCurrent);
        Assert.AreEqual(7, history.History.Count);
        var json = await op.GetStringAsync("/api/dashboard", ct);
        Assert.DoesNotContain("Synthetic Workflow", json);
        Assert.DoesNotContain("fixture@example.invalid", json);
        Assert.DoesNotContain("synthetic-dashboard-secret-reference", json);
        Assert.DoesNotContain(host.Secrets.OperatorToken, json);
        using var shell = await anon.GetAsync("/", ct);
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot", "dashboard", "index.html")))
        {
            Assert.AreEqual(HttpStatusCode.OK, shell.StatusCode);
            Assert.IsTrue(shell.Headers.Contains("Content-Security-Policy"));
            Assert.IsTrue(shell.Headers.CacheControl?.NoStore);
            string html = await shell.Content.ReadAsStringAsync(ct);
            Assert.DoesNotContain(host.Secrets.OperatorToken, html);
            var assets = System.Text.RegularExpressions.Regex.Matches(html, @"/assets/index-[A-Za-z0-9_-]{8,32}\.(js|css)");
            Assert.IsTrue(assets.Count >= 2);
            foreach (System.Text.RegularExpressions.Match asset in assets)
                await ExpectAsync(anon.GetAsync(asset.Value, ct), HttpStatusCode.OK);
        }
        else Assert.AreEqual(HttpStatusCode.NotFound, shell.StatusCode);
        await ExpectAsync(anon.GetAsync("/assets/secret.json", ct), HttpStatusCode.NotFound);
    }

    [TestMethod]
    public async Task DashboardActionsRequireOperatorAndExplicitConfirmedPurgeWithIndependentManifest()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var host = await ApiFixture.StartAsync(ct, recoveryManifest: true);
        await using var noManifest = await ApiFixture.StartAsync(ct);
        using var op = host.Client(host.Secrets.OperatorToken);
        using var service = host.Client(host.Secrets.ServiceToken);
        using var other = noManifest.Client(noManifest.Secrets.OperatorToken);
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = ProtectionKeyRing.LoadFromDirectory(host.Secrets.Settings["PRIVACYPIPE_KEY_DIRECTORY"], "1");
        var protector = new AuthenticatedPayloadProtector(keys);
        var owner = new OperatorId(host.Secrets.OperatorId);
        var clock = new WorkflowFixture.Clock(new(2018, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var fixture = await WorkflowFixture.CreateAsync(db, clock, "dashboard-controls", ct, assignedOwner: owner, fixtureProtector: protector,
            scope: ProfileScope.Discovery | ProfileScope.Removal | ProfileScope.Monitoring);
        var profiles = new PrivacyPipe.Application.Profiles.ProfileService(new PrivacyPipe.Infrastructure.Profiles.ProfileRepository(db, protector, clock), clock);
        var profile = (await profiles.GetMetadataAsync(owner, fixture.Profile, ct))!;
        string route = $"/api/profiles/{fixture.Profile.Value}";
        await ExpectAsync(service.PostAsJsonAsync("/api/ops/pause", new { paused = true }, ct), HttpStatusCode.Forbidden);
        try
        {
            await ExpectAsync(op.PostAsJsonAsync("/api/ops/pause", new { paused = true }, ct), HttpStatusCode.NoContent);
            var ops = await op.GetFromJsonAsync<PrivacyPipe.Infrastructure.Recovery.LocalOpsStatus>("/api/ops", ct);
            Assert.IsTrue(ops!.GloballyPaused);
        }
        finally { await ExpectAsync(op.PostAsJsonAsync("/api/ops/pause", new { paused = false }, ct), HttpStatusCode.NoContent); }
        var schedule = new { profileId = fixture.Profile.Value, site = fixture.Site.Value, minimumDays = 30 };
        await ExpectAsync(service.PostAsJsonAsync("/api/schedules", schedule, ct), HttpStatusCode.Forbidden);
        await ExpectAsync(other.PostAsJsonAsync("/api/schedules", schedule, ct), HttpStatusCode.NotFound);
        await ExpectAsync(op.PostAsJsonAsync("/api/schedules", schedule, ct), HttpStatusCode.OK);
        await ExpectAsync(op.PostAsJsonAsync($"/api/schedules/{fixture.Profile.Value}/{fixture.Site.Value}/pause", new { paused = true }, ct), HttpStatusCode.NoContent);
        var schedules = await op.GetFromJsonAsync<PrivacyPipe.Application.Monitoring.ScanScheduleView[]>("/api/schedules", ct);
        Assert.IsTrue(schedules!.Single().Paused);
        var notification = new PrivacyPipe.Api.Dashboard.NotificationPreference(true, "digest@operator.fixture.invalid", "UTC", new(9, 0), DayOfWeek.Monday);
        await ExpectAsync(service.PostAsJsonAsync("/api/notifications/settings", notification, ct), HttpStatusCode.Forbidden);
        await ExpectAsync(op.PostAsJsonAsync("/api/notifications/settings", notification, ct), HttpStatusCode.NoContent);
        Assert.AreEqual(notification, await op.GetFromJsonAsync<PrivacyPipe.Api.Dashboard.NotificationPreference>("/api/notifications/settings", ct));
        await ExpectAsync(service.GetAsync("/api/audit", ct), HttpStatusCode.Forbidden);
        var audit = await op.GetStringAsync("/api/audit", ct);
        Assert.DoesNotContain("Synthetic Workflow", audit);
        Assert.DoesNotContain(host.Secrets.OperatorToken, audit);

        await ExpectAsync(op.PostAsJsonAsync(route + "/export", new { confirmed = false }, ct), HttpStatusCode.BadRequest);
        await ExpectAsync(other.PostAsJsonAsync(route + "/export", new { confirmed = true }, ct), HttpStatusCode.NotFound);
        using (var exported = await op.PostAsJsonAsync(route + "/export", new { confirmed = true }, ct))
        {
            Assert.AreEqual(HttpStatusCode.OK, exported.StatusCode);
            Assert.IsTrue((await exported.Content.ReadAsByteArrayAsync(ct)).AsSpan().StartsWith("PP01"u8));
            Assert.IsTrue(exported.Headers.CacheControl?.NoStore);
        }

        var approved = new { version = profile.Version, confirmation = "PURGE" };
        await ExpectAsync(op.PostAsJsonAsync(route + "/purge", new { version = profile.Version, confirmation = "cancel" }, ct), HttpStatusCode.BadRequest);
        await ExpectAsync(op.PostAsJsonAsync(route + "/purge", new { version = Guid.NewGuid(), confirmation = "PURGE" }, ct), HttpStatusCode.Conflict);
        await ExpectAsync(service.PostAsJsonAsync(route + "/purge", approved, ct), HttpStatusCode.Forbidden);
        await ExpectAsync(other.PostAsJsonAsync(route + "/purge", approved, ct), HttpStatusCode.Conflict);
        Assert.IsNotNull(await profiles.GetMetadataAsync(owner, fixture.Profile, ct));
        await ExpectAsync(op.PostAsJsonAsync(route + "/purge", approved, ct), HttpStatusCode.OK);
        await ExpectAsync(op.GetAsync(route, ct), HttpStatusCode.NotFound);
        var manifest = new PrivacyPipe.Infrastructure.Recovery.ProtectedDeletionManifestFile(
            host.Secrets.Settings["PRIVACYPIPE_DELETION_MANIFEST_DIRECTORY"]!, host.Secrets.Settings["PRIVACYPIPE_DELETION_MANIFEST_KEY_FILE"]!);
        await manifest.VerifySynchronizedAsync(db, ct);
        Assert.IsTrue((await manifest.ReadAsync(ct)).Markers.Count >= 2);
        Assert.IsEmpty((await op.GetFromJsonAsync<PrivacyPipe.Application.Monitoring.ScanScheduleView[]>("/api/schedules", ct))!);
    }

    private static async Task ExpectAsync(Task<HttpResponseMessage> request, HttpStatusCode status)
    {
        using var response = await request;
        Assert.AreEqual(status, response.StatusCode);
    }

    [TestMethod]
    public async Task CliUsesSamePolicyAndStableRedactedOutput()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var host = await ApiFixture.StartAsync(ct);
        using var op = host.Client(host.Secrets.OperatorToken);
        using var service = host.Client(host.Secrets.ServiceToken);
        using var cli = new PrivacyPipe.Cli.LocalApiClient(op.BaseAddress!.Port, host.Secrets.Settings["PRIVACYPIPE_OPERATOR_TOKEN_FILE"]!);
        using var denied = new PrivacyPipe.Cli.LocalApiClient(op.BaseAddress.Port, host.Secrets.Settings["PRIVACYPIPE_SERVICE_TOKEN_FILE"]!);
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = ProtectionKeyRing.LoadFromDirectory(host.Secrets.Settings["PRIVACYPIPE_KEY_DIRECTORY"], "1");
        var protector = new AuthenticatedPayloadProtector(keys);
        var owner = new OperatorId(host.Secrets.OperatorId);
        var clock = new WorkflowFixture.Clock(new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var profiles = new PrivacyPipe.Application.Profiles.ProfileService(new PrivacyPipe.Infrastructure.Profiles.ProfileRepository(db, protector, clock), clock);
        var profile = await profiles.CreateAsync(owner, AuthorizationKind.Self, ProfileScope.Discovery, true, new ProfileDetails("Synthetic CLI Identity"), ct);
        var registry = new PrivacyPipe.Brokers.PilotFixtures.PilotFixtureRegistry(clock.Now);
        await new PrivacyPipe.Application.Brokers.BrokerRegistryService(new PrivacyPipe.Infrastructure.Brokers.BrokerRegistryRepository(db), clock).ImportReviewedAsync(registry.Import(), ct);
        var requestId = Guid.NewGuid();
        string[] args = ["discovery", profile.Id.Value.ToString(), registry.DirectoryEmail.Id.Value, requestId.ToString(), "--confirm-fixture"];
        var before = await cli.OverviewAsync(ct);
        Assert.AreEqual(0, before.ExitCode);
        Assert.AreEqual(3, (await denied.PendingAsync(ct)).ExitCode);
        Assert.AreEqual(2, (await PrivacyPipe.Cli.CliCommands.RunAsync(cli, args[..4], ct)).ExitCode);
        Assert.AreEqual(2, (await PrivacyPipe.Cli.CliCommands.RunAsync(cli, ["case", "../../profiles"], ct)).ExitCode);
        Assert.AreEqual(4, (await cli.HistoryAsync(Guid.NewGuid(), ct)).ExitCode);
        Assert.AreEqual(0, (await cli.PendingAsync(ct)).ExitCode);
        Assert.AreEqual(before.Output.GetRawText(), (await cli.OverviewAsync(ct)).Output.GetRawText());
        try
        {
            Assert.AreEqual(0, (await cli.PauseAsync(true, ct)).ExitCode);
            Assert.AreEqual(5, (await PrivacyPipe.Cli.CliCommands.RunAsync(cli, args, ct)).ExitCode);
            Assert.AreEqual(3, (await denied.PauseAsync(false, ct)).ExitCode);
        }
        finally { Assert.AreEqual(0, (await cli.PauseAsync(false, ct)).ExitCode); }
        Assert.AreEqual(3, (await PrivacyPipe.Cli.CliCommands.RunAsync(denied, args, ct)).ExitCode);
        var run = await PrivacyPipe.Cli.CliCommands.RunAsync(cli, args, ct);
        Assert.AreEqual(0, run.ExitCode);
        Assert.AreEqual((int)PrivacyPipe.Application.Brokers.AdapterFailure.MissingFixture, run.Output.GetProperty("failure").GetInt32());
        Assert.AreEqual(run.Output.GetRawText(), (await PrivacyPipe.Cli.CliCommands.RunAsync(cli, args, ct)).Output.GetRawText());
        Assert.DoesNotContain("Synthetic CLI Identity", run.Output.GetRawText());
        Assert.DoesNotContain(host.Secrets.OperatorToken, run.Output.GetRawText());
        await profiles.RevokeAsync(owner, profile.Id, ct);
        Assert.AreEqual(4, (await PrivacyPipe.Cli.CliCommands.RunAsync(cli, args, ct)).ExitCode);
    }

    [TestMethod]
    public async Task McpCredentialReadsOnlyOneProfileAndMatchesOperatorViews()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        using var secrets = new ApiTestSecrets();
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = ProtectionKeyRing.LoadFromDirectory(secrets.Settings["PRIVACYPIPE_KEY_DIRECTORY"], "1");
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = new WorkflowFixture.Clock(new(2024, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var owner = new OperatorId(secrets.OperatorId);
        var allowed = await WorkflowFixture.CreateAsync(db, clock, "mcp-allowed", ct, assignedOwner: owner, fixtureProtector: protector);
        var denied = await WorkflowFixture.CreateAsync(db, clock, "mcp-denied", ct, assignedOwner: owner, fixtureProtector: protector);
        var lifecycle = new PrivacyPipe.Infrastructure.Cases.CaseLifecycle(db, clock);
        var caseId = (await lifecycle.FindAsync(owner, allowed.Profile, new("workflow-mcp-allowed"), ct))!.Id.Value;
        var deniedId = (await lifecycle.FindAsync(owner, denied.Profile, new("workflow-mcp-denied"), ct))!.Id.Value;
        string token = secrets.EnableMcp(allowed.Profile.Value);
        await using var host = await ApiFixture.StartAsync(ct, suppliedSecrets: secrets);
        using var op = host.Client(secrets.OperatorToken);
        using var mcp = host.Client(token);
        using var service = host.Client(secrets.ServiceToken);
        using var client = new PrivacyPipe.Cli.LocalApiClient(op.BaseAddress!.Port, secrets.Settings["PRIVACYPIPE_MCP_TOKEN_FILE"]!);
        await ExpectAsync(op.GetAsync("/api/mcp/status", ct), HttpStatusCode.Forbidden);
        await ExpectAsync(service.GetAsync("/api/mcp/status", ct), HttpStatusCode.Forbidden);
        await ExpectAsync(mcp.GetAsync("/api/dashboard", ct), HttpStatusCode.Forbidden);
        await ExpectAsync(mcp.GetAsync($"/api/profiles/{allowed.Profile.Value}", ct), HttpStatusCode.Forbidden);
        await ExpectAsync(mcp.PostAsJsonAsync("/api/ops/pause", new { paused = true }, ct), HttpStatusCode.Forbidden);
        await ExpectAsync(mcp.PostAsJsonAsync("/api/discovery/fixture", new { confirmed = true }, ct), HttpStatusCode.Forbidden);
        await ExpectAsync(mcp.GetAsync("/api/pending-actions", ct), HttpStatusCode.Forbidden);
        var history = await client.McpHistoryAsync(caseId, ct);
        Assert.AreEqual(0, history.ExitCode);
        Assert.AreEqual(await op.GetStringAsync($"/api/dashboard/cases/{caseId}", ct), history.Output.GetRawText());
        Assert.AreEqual(4, (await client.McpHistoryAsync(deniedId, ct)).ExitCode);
        Assert.AreEqual(0, (await client.McpStatusAsync(ct)).ExitCode);
        var evidence = new ProtectedEvidenceStore(db, protector, clock);
        var journal = new PendingActionStore(db, TimeProvider.System);
        var store = new SyntheticAttemptStore(db, clock, new(globalDaily: 100));
        foreach (var fixture in new[] { allowed, denied })
        {
            var payload = (await evidence.AddAsync(owner, fixture.Profile, EvidenceCategory.Correspondence, "synthetic-mcp-payload", ct))!.Value;
            var document = (await evidence.AddAsync(owner, fixture.Profile, EvidenceCategory.Verification, "synthetic-mcp-private", ct))!.Value;
            Assert.IsTrue(await store.RegisterAsync(new(owner, fixture.Profile, fixture.Attempt, fixture.Site, fixture.Channel, payload), ct));
            Assert.AreEqual(AttemptStatus.AwaitingResponse, (await store.TickAsync(fixture.Attempt, ct)).Status);
            Assert.IsNotNull(await journal.RequestAsync(owner, fixture.Profile, fixture.Attempt,
                new(Guid.NewGuid(), PendingActionKind.SensitiveDocument, document, TimeProvider.System.GetUtcNow().AddDays(1)), ct));
        }
        var list = await client.McpPendingAsync(ct);
        var notices = System.Text.Json.JsonSerializer.Deserialize<PendingActionNotice[]>(list.Output, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        Assert.HasCount(1, notices);
        Assert.AreEqual(allowed.Profile, notices[0].Profile);
        Assert.DoesNotContain("synthetic-mcp-private", list.Output.GetRawText());
        Assert.DoesNotContain(token, list.Output.GetRawText());
        await VerifyMcpProcessAsync(op.BaseAddress.Port, secrets.Settings["PRIVACYPIPE_MCP_TOKEN_FILE"]!, caseId, deniedId, ct);
        var profiles = new PrivacyPipe.Application.Profiles.ProfileService(new PrivacyPipe.Infrastructure.Profiles.ProfileRepository(db, protector, clock), clock);
        await profiles.RevokeAsync(owner, allowed.Profile, ct);
        Assert.AreEqual(4, (await client.McpHistoryAsync(caseId, ct)).ExitCode);
        Assert.AreEqual(0, (await client.McpPendingAsync(ct)).Output.GetArrayLength());
    }

    private static async Task VerifyMcpProcessAsync(int port, string file, Guid caseId, Guid deniedId, CancellationToken ct)
    {
        var start = new System.Diagnostics.ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(typeof(PrivacyPipe.Mcp.ReadTools).Assembly.Location);
        start.Environment.Clear();
        start.Environment["PRIVACYPIPE_API_PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        start.Environment["PRIVACYPIPE_MCP_TOKEN_FILE"] = file;
        start.Environment["DOTNET_ROOT"] = Path.GetDirectoryName(Environment.ProcessPath!);
        using var process = System.Diagnostics.Process.Start(start)!;
        async Task<System.Text.Json.JsonElement> Call(int id, string method, object parameters)
        {
            await process.StandardInput.WriteLineAsync(System.Text.Json.JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = parameters }));
            await process.StandardInput.FlushAsync(ct);
            string line = (await process.StandardOutput.ReadLineAsync(ct))!;
            Assert.IsNotNull(line);
            using var doc = System.Text.Json.JsonDocument.Parse(line);
            Assert.AreEqual(id, doc.RootElement.GetProperty("id").GetInt32());
            return doc.RootElement.Clone();
        }
        try
        {
            var initialized = await Call(1, "initialize", new { protocolVersion = "2025-11-25", capabilities = new { }, clientInfo = new { name = "fixture", version = "1" } });
            Assert.IsTrue(initialized.TryGetProperty("result", out _));
            await process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
            var tools = (await Call(2, "tools/list", new { })).GetProperty("result").GetProperty("tools");
            CollectionAssert.AreEquivalent(new[] { "status", "case_history", "pending" }, tools.EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToArray());
            var read = (await Call(3, "tools/call", new { name = "case_history", arguments = new { caseId } })).GetProperty("result").GetProperty("structuredContent");
            Assert.AreEqual(0, read.GetProperty("exitCode").GetInt32());
            var blocked = (await Call(4, "tools/call", new { name = "case_history", arguments = new { caseId = deniedId } })).GetProperty("result").GetProperty("structuredContent");
            Assert.AreEqual(4, blocked.GetProperty("exitCode").GetInt32());
            var unknown = await Call(5, "tools/call", new { name = "shell", arguments = new { command = "ignored" } });
            Assert.IsTrue(unknown.TryGetProperty("error", out _) || unknown.GetProperty("result").GetProperty("isError").GetBoolean());
        }
        finally
        {
            process.StandardInput.Close();
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
        }
    }

    private sealed class ApiFixture : IAsyncDisposable
    {
        private readonly WebApplication app;
        internal ApiTestSecrets Secrets { get; }
        internal ConcurrentQueue<string> Logs { get; }
        private readonly Uri baseAddress;

        private ApiFixture(WebApplication app, ApiTestSecrets secrets, ConcurrentQueue<string> logs)
        {
            this.app = app;
            Secrets = secrets;
            Logs = logs;
            baseAddress = new Uri(app.Urls.Single());
            Assert.AreEqual("127.0.0.1", baseAddress.Host);
        }

        internal static async Task<ApiFixture> StartAsync(CancellationToken ct, bool recoveryManifest = false, ApiTestSecrets? suppliedSecrets = null)
        {
            var secrets = suppliedSecrets ?? new ApiTestSecrets();
            WebApplication? app = null;
            try
            {
                await using (var verification = await TestDatabase.OpenVerifiedAsync(ct))
                {
                    // The real test database/role is verified before building the API.
                    if (recoveryManifest)
                    {
                        var manifest = secrets.EnableManifest();
                        await manifest.MergeAsync(await new PrivacyPipe.Infrastructure.Retention.ProfilePurgeService(verification, TimeProvider.System)
                            .ReadManifestAsync(ct), ct);
                    }
                }

                var (port, password) = TestDatabase.ReadSettings();
                var options = LocalDatabase.CreateOptions(port, password, TestDatabase.Name, TestDatabase.Role);
                var builder = WebApplication.CreateBuilder(new WebApplicationOptions
                {
                    ApplicationName = typeof(ApiHost).Assembly.GetName().Name,
                    EnvironmentName = "Production",
                });
                builder.Configuration.AddInMemoryCollection(secrets.Settings);
                var logs = new ConcurrentQueue<string>();
                builder.Logging.ClearProviders();
                builder.Logging.AddProvider(new CaptureProvider(logs));
                app = await ApiHost.BuildAsync(builder, options);
                await app.StartAsync(ct);
                return new ApiFixture(app, secrets, logs);
            }
            catch
            {
                if (app is not null)
                {
                    await app.DisposeAsync();
                }

                secrets.Dispose();
                throw;
            }
        }

        internal HttpClient Client(string? token = null)
        {
            var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
            {
                BaseAddress = baseAddress,
                Timeout = TimeSpan.FromSeconds(10),
            };
            if (token is not null)
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            return client;
        }

        public async ValueTask DisposeAsync()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                await app.StopAsync(timeout.Token);
            }
            finally
            {
                await app.DisposeAsync();
                Secrets.Dispose();
            }
        }
    }

    private sealed class CaptureProvider(ConcurrentQueue<string> messages) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(messages);
        public void Dispose() { }
    }

    private sealed class CaptureLogger(ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => messages.Enqueue(formatter(state, exception) + exception?.ToString());
    }
}
