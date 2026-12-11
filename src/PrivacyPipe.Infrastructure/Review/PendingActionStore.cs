using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Evidence;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Review;

/// <summary>Explicit fictional review requests and approvals. Never grants outbound or upload permission.</summary>
public sealed class PendingActionStore(PrivacyPipeDbContext context, TimeProvider clock)
{
    public async Task<PendingActionDetail?> RequestAsync(OperatorId owner, ProfileId profile, AttemptId attempt,
        PendingActionRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var expiry = request.ExpiresAt.ToUniversalTime();
        expiry = expiry.AddTicks(-(expiry.Ticks % 10));
        if (request.Id == Guid.Empty || !Enum.IsDefined(request.Kind) || expiry <= now || expiry > now.AddDays(30) ||
            (request.Kind == PendingActionKind.SensitiveDocument && request.Evidence is null))
            throw new ArgumentException("Invalid bounded review request.");

        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var current = await LockProfileAsync(owner, profile, ct);
        var plan = await PlanAsync(owner, profile, attempt, ct);
        if (current?.Metadata().Allows(ProfileScope.Removal) != true || plan is null || current.Version != plan.ProfileVersion ||
            !await context.Set<AttemptRow>().AnyAsync(row => row.Id == attempt.Value &&
                (row.Status == AttemptStatus.AwaitingResponse || row.Status == AttemptStatus.AwaitingAction || row.Status == AttemptStatus.FollowUpDue), ct))
            return null;
        var destination = await DestinationAsync(context, plan, ct);
        if (destination is null || (request.Evidence is { } evidence && !await context.Set<EvidenceRow>().AnyAsync(row =>
            row.Id == evidence.Value && row.OwnerId == owner.Value && row.ProfileId == profile.Value &&
            (request.Kind != PendingActionKind.SensitiveDocument || row.Category == EvidenceCategory.Verification), ct)))
            return null;

        var existing = await context.Set<PendingActionRow>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == request.Id, ct);
        if (existing is not null)
            return existing.OwnerId == owner.Value && existing.ProfileId == profile.Value && existing.AttemptId == attempt.Value &&
                existing.Kind == request.Kind && existing.EvidenceId == request.Evidence?.Value &&
                existing.ExpiresAt == expiry && existing.ProfileVersion == current.Version ? existing.Detail(now) : null;
        if (await context.Set<SyntheticEventRow>().AnyAsync(row => row.Id == request.Id, ct)) return null;

        var pending = NewRow(plan, request.Id, request.Kind, request.Evidence?.Value, now, expiry, destination);
        context.Add(pending);
        await AppendEventAsync(context, attempt.Value, request.Id, SyntheticEventKind.PendingAction, now, ct);
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return pending.Detail(now);
    }

    public async Task<IReadOnlyList<PendingActionNotice>> ListAsync(OperatorId owner, int offset, int limit, CancellationToken ct, Guid? allowedProfile = null)
    {
        if (offset < 0 || limit is < 1 or > 100) throw new ArgumentException("Invalid review page.");
        var rows = await Visible(owner).Where(row => allowedProfile == null || row.ProfileId == allowedProfile).OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
            .Skip(offset).Take(limit).ToListAsync(ct);
        var now = clock.GetUtcNow();
        return rows.Select(row => row.Notice(now)).ToArray();
    }

    public async Task<PendingActionDetail?> FindAsync(OperatorId owner, Guid id, CancellationToken ct) =>
        (await Visible(owner).SingleOrDefaultAsync(row => row.Id == id, ct))?.Detail(clock.GetUtcNow());

    public async Task<EvidenceReference?> GetEvidenceAsync(OperatorId owner, Guid id, IEvidenceReferenceStore evidenceStore, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var row = await Visible(owner).SingleOrDefaultAsync(item => item.Id == id, ct);
        if (row?.EvidenceId is not { } evidence) return null;
        var current = await LockProfileAsync(owner, new(row.ProfileId), ct);
        if (current?.Metadata().Allows(ProfileScope.Removal) != true || current.Version != row.ProfileVersion)
            return null;
        try
        {
            var reference = await evidenceStore.GetAsync(owner, new(row.ProfileId), new(evidence), ct);
            await tx.CommitAsync(ct);
            return reference;
        }
        catch (ProtectedStorageException)
        {
            // Preserve the protected store's sanitized failed-read audit.
            await tx.CommitAsync(ct);
            throw;
        }
    }

    public async Task<ReviewResolution> ResolveAsync(OperatorId owner, Guid id, PendingActionResolution resolution, CancellationToken ct)
    {
        if (id == Guid.Empty || resolution.Revision < 1 || !Enum.IsDefined(resolution.Decision) ||
            resolution.ApprovedDestination?.Length > 2048)
            throw new ArgumentException("Invalid approval request.");

        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var initial = await Visible(owner).SingleOrDefaultAsync(row => row.Id == id, ct);
        if (initial is null) return new(ReviewResolutionStatus.NotFound);
        var current = await LockProfileAsync(owner, new(initial.ProfileId), ct);
        if (current?.Metadata().Allows(ProfileScope.Removal) != true || current.Version != initial.ProfileVersion)
            return new(ReviewResolutionStatus.NotFound);
        var row = await context.Set<PendingActionRow>().SingleAsync(item => item.Id == id && item.OwnerId == owner.Value, ct);
        await context.Entry(row).ReloadAsync(ct);
        var now = clock.GetUtcNow();
        if (row.Decision is not null || resolution.Revision != 1)
            return new(ReviewResolutionStatus.Conflict);
        if (row.ExpiresAt <= now) return new(ReviewResolutionStatus.Expired);
        var plan = await PlanAsync(owner, new(row.ProfileId), new(row.AttemptId), ct);
        if (plan is null || plan.ProfileVersion != current.Version ||
            !await context.Set<AttemptRow>().AnyAsync(item => item.Id == row.AttemptId && item.Status == AttemptStatus.AwaitingAction, ct))
            return new(ReviewResolutionStatus.Conflict);

        bool sensitive = row.Kind == PendingActionKind.SensitiveDocument && resolution.Decision == ReviewDecision.Approve;
        if (sensitive ? (row.EvidenceId is null || resolution.ApprovedEvidence?.Value != row.EvidenceId ||
            resolution.ApprovedDestination != row.Destination || await DestinationAsync(context, plan, ct) != row.Destination) :
            (resolution.ApprovedEvidence is not null || resolution.ApprovedDestination is not null))
            return new(ReviewResolutionStatus.BindingMismatch);

        row.Decision = resolution.Decision;
        row.ResolvedAt = now;
        if (resolution.Decision == ReviewDecision.Approve)
            await AppendEventAsync(context, row.AttemptId, Guid.NewGuid(), SyntheticEventKind.ActionResolved, now, ct);
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(ReviewResolutionStatus.Recorded, resolution.Decision == ReviewDecision.Approve ? new AttemptId(row.AttemptId) : null);
    }

    // Caller holds the current profile/policy lock and saves the task and review in the same transaction.
    internal static async Task RecordFixtureReviewLockedAsync(PrivacyPipeDbContext db, SyntheticPlanRow plan,
        PendingActionKind kind, DateTimeOffset now, CancellationToken ct)
    {
        var destination = await DestinationAsync(db, plan, ct) ?? throw new InvalidOperationException("Reviewed fixture destination unavailable.");
        var id = Guid.NewGuid();
        if (kind is not (PendingActionKind.AccessRestriction or PendingActionKind.AgentAnalysisReview))
            throw new ArgumentException("Unsupported fixture review category.");
        db.Add(NewRow(plan, id, kind, null, now, now.AddDays(7), destination));
        await AppendEventAsync(db, plan.AttemptId, id, SyntheticEventKind.PendingAction, now, ct);
    }

    // Invoked under the workflow's profile lock; idempotent after an activity retry.
    internal static async Task RecordEventAsync(PrivacyPipeDbContext db, SyntheticPlanRow plan, SyntheticEventRow evt, CancellationToken ct)
    {
        if (await db.Set<PendingActionRow>().AnyAsync(row => row.Id == evt.Id && row.AttemptId == plan.AttemptId, ct)) return;
        var destination = await DestinationAsync(db, plan, ct) ?? throw new InvalidOperationException("Reviewed fixture destination unavailable.");
        db.Add(NewRow(plan, evt.Id, PendingActionKind.ResponseReview, evt.EvidenceId, evt.QueuedAt,
            evt.QueuedAt.AddDays(7), destination));
    }

    // A signal is only a recheck hint. Current approval, expiry, scope and plan are verified before resuming.
    internal static async Task<bool> ConsumeApprovalsAsync(PrivacyPipeDbContext db, SyntheticPlanRow plan, DateTimeOffset now, CancellationToken ct)
    {
        var rows = await db.Set<PendingActionRow>().Where(row => row.AttemptId == plan.AttemptId && row.ConsumedAt == null).ToListAsync(ct);
        foreach (var row in rows) await db.Entry(row).ReloadAsync(ct);
        rows.AddRange(db.Set<PendingActionRow>().Local.Where(row => row.AttemptId == plan.AttemptId &&
            db.Entry(row).State == EntityState.Added));
        var destination = await DestinationAsync(db, plan, ct);
        if (rows.Count == 0 || destination is null || rows.Any(row => row.OwnerId != plan.OwnerId ||
            row.ProfileId != plan.ProfileId || row.ProfileVersion != plan.ProfileVersion || row.SiteId != plan.SiteId ||
            row.Channel != plan.Channel || row.Destination != destination || row.Status(now) != PendingActionStatus.Approved))
            return false;
        foreach (var row in rows) row.ConsumedAt = now;
        return true;
    }

    private IQueryable<PendingActionRow> Visible(OperatorId owner) =>
        context.Set<PendingActionRow>().AsNoTracking().Where(row => row.OwnerId == owner.Value &&
            context.Set<ProfileRow>().Any(p => p.OwnerId == owner.Value && p.Id == row.ProfileId &&
                p.Version == row.ProfileVersion && p.RevokedAt == null && (p.Scope & ProfileScope.Removal) != 0));

    private Task<ProfileRow?> LockProfileAsync(OperatorId owner, ProfileId profile, CancellationToken ct) =>
        context.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles WHERE "OwnerId"={owner.Value} AND "Id"={profile.Value} FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);

    private Task<SyntheticPlanRow?> PlanAsync(OperatorId owner, ProfileId profile, AttemptId attempt, CancellationToken ct) =>
        context.Set<SyntheticPlanRow>().AsNoTracking().SingleOrDefaultAsync(row => row.OwnerId == owner.Value &&
            row.ProfileId == profile.Value && row.AttemptId == attempt.Value, ct);

    private static async Task<string?> DestinationAsync(PrivacyPipeDbContext db, SyntheticPlanRow plan, CancellationToken ct)
    {
        var site = await new BrokerRegistryRepository(db).FindSiteAsync(new(plan.SiteId), ct);
        if (site?.RelationshipEvidence.Kind != RegistrySourceKind.FictionalFixture || !site.Policy.Reviewed) return null;
        var channels = site.Channels.Where(channel => channel.Enabled && channel.Kind == plan.Channel &&
            channel.Evidence?.Kind == RegistrySourceKind.FictionalFixture).ToArray();
        return channels.Length == 1 && channels[0].Destination!.AbsoluteUri.Length <= 2048 ? channels[0].Destination!.AbsoluteUri : null;
    }

    private static PendingActionRow NewRow(SyntheticPlanRow plan, Guid id, PendingActionKind kind, Guid? evidence,
        DateTimeOffset now, DateTimeOffset expiry, string destination) => new()
        {
            Id = id,
            OwnerId = plan.OwnerId,
            ProfileId = plan.ProfileId,
            ProfileVersion = plan.ProfileVersion,
            AttemptId = plan.AttemptId,
            SiteId = plan.SiteId,
            Channel = plan.Channel,
            Destination = destination,
            Kind = kind,
            EvidenceId = evidence,
            CreatedAt = now,
            ExpiresAt = expiry,
        };

    private static async Task AppendEventAsync(PrivacyPipeDbContext db, Guid attempt, Guid id, SyntheticEventKind kind,
        DateTimeOffset now, CancellationToken ct)
    {
        int sequence = checked(1 + (await db.Set<SyntheticEventRow>().Where(row => row.AttemptId == attempt)
            .MaxAsync(row => (int?)row.Sequence, ct) ?? 0));
        db.Add(new SyntheticEventRow { Id = id, AttemptId = attempt, Sequence = sequence, Kind = kind, QueuedAt = now });
    }
}
