using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Browser;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Review;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Browser;

/// <summary>Local durable preview queue. The only worker grant is a short-lived credential for one opaque task.</summary>
public sealed class FixtureBrowserTaskStore(PrivacyPipeDbContext db, TimeProvider clock)
{
    public async Task<BrowserTaskView?> EnqueueAsync(OperatorId owner, ProfileId profile, AttemptId attempt,
        Guid id, BrowserFixtureScenario scenario, DateTimeOffset expires, CancellationToken ct)
    {
        expires = expires.ToUniversalTime();
        expires = expires.AddTicks(-(expires.Ticks % 10));
        var now = clock.GetUtcNow();
        if (id == Guid.Empty || !Enum.IsDefined(scenario) || expires <= now || expires > now.AddDays(1))
            throw new ArgumentException("Invalid bounded browser task.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var global = await new LocalPolicyJournal(db, clock, new()).LockGlobalAsync(ct);
        var authorized = await CheckAsync(owner.Value, profile.Value, attempt.Value, global.Paused, ct);
        if (authorized is null) return null;
        var existing = await db.Set<BrowserTaskRow>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct);
        if (existing is not null)
            return existing.OwnerId == owner.Value && existing.ProfileId == profile.Value && existing.AttemptId == attempt.Value &&
                existing.ProfileVersion == authorized.Value.Plan.ProfileVersion && existing.Scenario == scenario && existing.ExpiresAt == expires
                ? existing.View(now) : null;
        var task = new BrowserTaskRow
        {
            Id = id,
            OwnerId = owner.Value,
            ProfileId = profile.Value,
            ProfileVersion = authorized.Value.Plan.ProfileVersion,
            AttemptId = attempt.Value,
            SessionReference = Guid.NewGuid(),
            Scenario = scenario,
            ExpiresAt = expires,
            State = BrowserTaskState.Queued,
        };
        db.Add(task);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return task.View(now);
    }

    public async Task<BrowserTaskView?> FindAsync(OperatorId owner, Guid id, CancellationToken ct)
    {
        var task = await db.Set<BrowserTaskRow>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.OwnerId == owner.Value &&
            db.Set<ProfileRow>().Any(p => p.OwnerId == owner.Value && p.Id == row.ProfileId && p.Version == row.ProfileVersion &&
                p.RevokedAt == null && (p.Scope & ProfileScope.Removal) != 0), ct);
        return task?.View(clock.GetUtcNow());
    }

    public async Task<BrowserTaskCredential?> AssignAsync(OperatorId owner, Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var (task, _) = await LoadAsync(id, owner.Value, ct);
        var now = clock.GetUtcNow();
        if (task is null || task.View(now).State is not (BrowserTaskState.Queued or BrowserTaskState.Retryable or BrowserTaskState.Running) ||
            task.LeaseUntil > now) return null;
        byte[] secret = RandomNumberGenerator.GetBytes(32);
        try
        {
            task.CredentialDigest = SHA256.HashData(secret);
            task.LeaseUntil = task.ExpiresAt < now.AddMinutes(5) ? task.ExpiresAt : now.AddMinutes(5);
            task.State = BrowserTaskState.Queued;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(id, Convert.ToHexString(secret));
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }

    public async Task<BrowserFixtureTask?> ClaimAsync(BrowserTaskCredential credential, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var (task, _) = await LoadAsync(credential.TaskId, null, ct);
        var now = clock.GetUtcNow();
        if (task is null || task.State != BrowserTaskState.Queued || !ValidGrant(task, credential, now)) return null;
        task.State = BrowserTaskState.Running;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(task.Id, task.Scenario, task.SessionReference, task.ExpiresAt);
    }

    public async Task<bool> CompleteAsync(BrowserTaskCredential credential, BrowserFixtureOutcome outcome, CancellationToken ct)
    {
        if (!Enum.IsDefined(outcome)) throw new ArgumentException("Invalid fixture preview outcome.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var (task, authorized) = await LoadAsync(credential.TaskId, null, ct);
        var now = clock.GetUtcNow();
        if (task is null || authorized is null || task.State != BrowserTaskState.Running || !ValidGrant(task, credential, now) ||
            (outcome == BrowserFixtureOutcome.PreviewPrepared && task.Scenario != BrowserFixtureScenario.FormPreview) ||
            (outcome == BrowserFixtureOutcome.ChallengeDetected && task.Scenario != BrowserFixtureScenario.Challenge)) return false;
        task.State = outcome switch
        {
            BrowserFixtureOutcome.PreviewPrepared => BrowserTaskState.PreviewPrepared,
            BrowserFixtureOutcome.NavigationDenied => BrowserTaskState.NavigationDenied,
            BrowserFixtureOutcome.RetryableFailure => BrowserTaskState.Retryable,
            _ => BrowserTaskState.ReviewRequired,
        };
        if (outcome == BrowserFixtureOutcome.ChallengeDetected)
        {
            // Only a reviewed registry alternative, never a link read from a page.
            var alternatives = authorized.Value.Site.Channels.Where(channel => channel.Kind == BrokerChannelKind.OptOutEmail &&
                channel.Enabled && channel.Evidence?.Kind == RegistrySourceKind.FictionalFixture).ToArray();
            if (alternatives.Length == 1)
            {
                task.ReviewedAlternative = alternatives[0].Kind;
                task.State = BrowserTaskState.AlternativeOffered;
            }
            else
            {
                await PendingActionStore.RecordFixtureReviewLockedAsync(db, authorized.Value.Plan, PrivacyPipe.Application.Review.PendingActionKind.AccessRestriction, now, ct);
            }
        }

        task.LastOutcomeAt = now;
        task.CredentialDigest = null;
        task.LeaseUntil = null;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private async Task<(BrowserTaskRow? Task, (SyntheticPlanRow Plan, BrokerSite Site)? Authorized)> LoadAsync(Guid id, Guid? owner, CancellationToken ct)
    {
        if (id == Guid.Empty) return (null, null);
        var global = await new LocalPolicyJournal(db, clock, new()).LockGlobalAsync(ct);
        var initial = await db.Set<BrowserTaskRow>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && (owner == null || row.OwnerId == owner), ct);
        if (initial is null) return (null, null);
        var check = await CheckAsync(initial.OwnerId, initial.ProfileId, initial.AttemptId, global.Paused, ct);
        if (check is null || check.Value.Plan.ProfileVersion != initial.ProfileVersion) return (null, null);
        var task = await db.Set<BrowserTaskRow>().SingleAsync(row => row.Id == id, ct);
        await db.Entry(task).ReloadAsync(ct);
        return (task, check);
    }

    private async Task<(SyntheticPlanRow Plan, BrokerSite Site)?> CheckAsync(Guid owner, Guid profile, Guid attempt, bool globalPause, CancellationToken ct)
    {
        if (globalPause) return null;
        var current = await db.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles WHERE "OwnerId"={owner} AND "Id"={profile} FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        var plan = await db.Set<SyntheticPlanRow>().AsNoTracking().SingleOrDefaultAsync(row => row.AttemptId == attempt &&
            row.OwnerId == owner && row.ProfileId == profile && row.Channel == BrokerChannelKind.OptOutForm, ct);
        if (current?.Metadata().Allows(ProfileScope.Removal) != true || plan is null || plan.ProfileVersion != current.Version)
            return null;
        var state = await db.Set<AttemptRow>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == attempt &&
            (row.Status == AttemptStatus.AwaitingResponse || row.Status == AttemptStatus.AwaitingAction || row.Status == AttemptStatus.FollowUpDue), ct);
        var site = await new BrokerRegistryRepository(db).FindSiteAsync(new(plan.SiteId), ct);
        if (state is null || site?.RelationshipEvidence.Kind != RegistrySourceKind.FictionalFixture || !site.Policy.Reviewed ||
            site.Channels.Count(c => c.Enabled && c.Kind == plan.Channel && c.Evidence?.Kind == RegistrySourceKind.FictionalFixture) != 1 ||
            await db.Set<PolicyPauseRow>().AnyAsync(row => row.Target == site.OrganizationId.Value && row.Paused, ct) ||
            await (from prior in db.Set<AttemptRow>()
                   join control in db.Set<AttemptControlRow>() on prior.Id equals control.AttemptId
                   where prior.CaseId == state.CaseId && (control.Stopped || control.Paused)
                   select prior.Id).AnyAsync(ct))
            return null;
        return (plan, site);
    }

    private static bool ValidGrant(BrowserTaskRow row, BrowserTaskCredential credential, DateTimeOffset now)
    {
        if (row.ExpiresAt <= now || row.LeaseUntil is null || row.LeaseUntil <= now || row.CredentialDigest is null ||
            credential.Secret is not { Length: 64 }) return false;
        byte[] bytes;
        try { bytes = Convert.FromHexString(credential.Secret); }
        catch (FormatException) { return false; }
        try { return CryptographicOperations.FixedTimeEquals(row.CredentialDigest, SHA256.HashData(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}
