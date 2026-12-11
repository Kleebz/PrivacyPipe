using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Application.Retention;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Recovery;
using PrivacyPipe.Infrastructure.Retention;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
[TestCategory("RecoveryIntegration")]
[DoNotParallelize]
public sealed class RecoveryIntegrationTests
{
    private static readonly OperatorId Owner = new(Guid.Parse("11111111-0030-4000-8000-000000000001"));
    private const string Target = "workflow-recovery-purge";
    private const string Retained = "workflow-recovery-retained";
    private static string Temp => Environment.GetEnvironmentVariable("PRIVACYPIPE_RECOVERY_FIXTURE_DIRECTORY") ??
        throw new InvalidOperationException("Use the disposable recovery harness.");
    private static ProtectionKeyRing FieldKeys() => ProtectionKeyRing.LoadFromDirectory(Path.Combine(Temp, "fields"), "1");
    private static async Task<(ProfileId Profile, AttemptId Attempt)> Find(PrivacyPipe.Infrastructure.Persistence.PrivacyPipeDbContext db,
        string site, CancellationToken ct)
    {
        var id = await db.Database.SqlQuery<Guid>($"""
            SELECT "ProfileId" AS "Value" FROM privacypipe.synthetic_attempt_plans WHERE "OwnerId"={Owner.Value} AND "SiteId"={site}
            """).SingleAsync(ct);
        var attempt = await db.Database.SqlQuery<Guid>($"""
            SELECT "AttemptId" AS "Value" FROM privacypipe.synthetic_attempt_plans WHERE "OwnerId"={Owner.Value} AND "SiteId"={site}
            """).SingleAsync(ct);
        return (new(id), new(attempt));
    }

    [TestMethod]
    public async Task SeedRecoverySource()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = FieldKeys();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = TimeProvider.System;
        var evidence = new ProtectedEvidenceStore(db, protector, clock);
        var worker = new SyntheticAttemptStore(db, clock, new());
        foreach (string suffix in new[] { "recovery-purge", "recovery-retained" })
        {
            var fixture = await WorkflowFixture.CreateAsync(db, clock, suffix, ct, assignedOwner: Owner, fixtureProtector: protector);
            var payload = (await evidence.AddAsync(Owner, fixture.Profile, EvidenceCategory.Correspondence, "synthetic-recovery-reference-" + suffix, ct))!.Value;
            Assert.IsTrue(await worker.RegisterAsync(new(Owner, fixture.Profile, fixture.Attempt, fixture.Site, fixture.Channel, payload), ct));
            Assert.AreEqual(AttemptStatus.AwaitingResponse, (await worker.TickAsync(fixture.Attempt, ct)).Status);
        }
    }

    [TestMethod]
    public async Task PurgeSourceAndSealIndependentManifest()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = FieldKeys();
        var clock = TimeProvider.System;
        var profiles = new ProfileService(new ProfileRepository(db, new AuthenticatedPayloadProtector(keys), clock), clock);
        var target = await Find(db, Target, ct);
        var version = (await profiles.GetMetadataAsync(Owner, target.Profile, ct))!.Version;
        var purge = new ProfilePurgeService(db, clock);
        Assert.AreEqual(PurgeStatus.Purged, (await purge.PurgeAsync(Owner, target.Profile, version, true, ct)).Status);
        var manifest = await purge.ReadManifestAsync(ct);
        byte[] key = File.ReadAllBytes(Path.Combine(Temp, "manifest.key"));
        byte[] serialized = JsonSerializer.SerializeToUtf8Bytes(manifest);
        try
        {
            var envelope = BackupEnvelope.Seal(serialized, key, BackupPurpose.DeletionManifest, clock.GetUtcNow(), new());
            await using var stream = new FileStream(Path.Combine(Temp, "manifest.ppb"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await stream.WriteAsync(envelope, ct);
            await stream.FlushAsync(ct);
            stream.Flush(flushToDisk: true);
        }
        finally { CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(serialized); }
    }

    [TestMethod]
    public async Task RestoreReconcilesPurgeWithPauseAndRetainsOtherProfile()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = FieldKeys();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = TimeProvider.System;
        var profiles = new ProfileService(new ProfileRepository(db, protector, clock), clock);
        var target = await Find(db, Target, ct);
        var retained = await Find(db, Retained, ct);
        // The backup is deliberately from before purge. No workers or API are running against it.
        Assert.IsNotNull(await profiles.GetMetadataAsync(Owner, target.Profile, ct));
        using (var wrong = TestProtectionKeys.Create())
        {
            var wrongProfiles = new ProfileService(new ProfileRepository(db, new AuthenticatedPayloadProtector(wrong), clock), clock);
            await Assert.ThrowsExactlyAsync<ProtectedStorageException>(() => wrongProfiles.GetAsync(Owner, retained.Profile, ct));
        }
        byte[] key = File.ReadAllBytes(Path.Combine(Temp, "manifest.key"));
        byte[] plaintext = BackupEnvelope.Open(File.ReadAllBytes(Path.Combine(Temp, "manifest.ppb")), key,
            BackupPurpose.DeletionManifest, clock.GetUtcNow());
        DeletionManifest manifest;
        try { manifest = JsonSerializer.Deserialize<DeletionManifest>(plaintext)!; }
        finally { CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(plaintext); }
        var reconciler = new DeletionReconciler(db, clock);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => reconciler.ReconcileAsync(manifest, ct));
        var policy = new LocalPolicyJournal(db, clock, new());
        await policy.SetPauseAsync(null, true, ct);
        Assert.AreEqual(1, await reconciler.ReconcileAsync(manifest, ct));
        Assert.AreEqual(0, await reconciler.ReconcileAsync(manifest, ct));
        Assert.IsNull(await profiles.GetMetadataAsync(Owner, target.Profile, ct));
        Assert.IsNotNull(await profiles.GetAsync(Owner, retained.Profile, ct));
        var worker = new SyntheticAttemptStore(db, clock, new());
        Assert.AreEqual(AttemptOutcome.Cancelled, (await worker.TickAsync(target.Attempt, ct)).Outcome);
        var paused = await policy.EvaluateAsync(new(Owner, retained.Profile, retained.Attempt, new(Retained),
            PrivacyPipe.Domain.Brokers.BrokerChannelKind.OptOutForm, ContactPurpose.InitialRemoval, false), false, ct);
        Assert.AreEqual(PolicyReason.Paused, paused.Reason);
        Assert.AreEqual(AttemptStatus.AwaitingResponse, (await worker.TickAsync(retained.Attempt, ct)).Status);
        Assert.IsTrue((await new ProfilePurgeService(db, clock).ReadManifestAsync(ct)).Markers.Count >= 2);
    }
}
