using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Outbox;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Outbox;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Retention;
using PrivacyPipe.Infrastructure.Review;

namespace PrivacyPipe.Infrastructure.Workflows;

/// <summary>Explicit fictional case simulation. No protected payload reads, network or sender.</summary>
public sealed class SyntheticAttemptStore(PrivacyPipeDbContext context, TimeProvider clock, PolicyLimits limits)
    : ISyntheticAttemptStore
{
    public async Task<bool> RegisterAsync(SyntheticAttemptPlan plan, CancellationToken ct)
    {
        RegistryValidation.Slug(plan.Site.Value);
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var profile = await LockProfileAsync(plan.Owner.Value, plan.Profile.Value, ct);
        if (profile?.Metadata().Allows(ProfileScope.Removal) != true) return false;
        var attempt = await context.Set<AttemptRow>().AsNoTracking().SingleOrDefaultAsync(row =>
            row.Id == plan.Attempt.Value && row.OwnerId == plan.Owner.Value && row.ProfileId == plan.Profile.Value, ct);
        if (attempt is null) return false;
        var site = await new BrokerRegistryRepository(context).FindSiteAsync(plan.Site, ct);
        string organization = await context.Set<CaseRow>().Where(row => row.Id == attempt.CaseId)
            .Select(row => row.OrganizationId).SingleAsync(ct);
        if (site?.RelationshipEvidence.Kind != RegistrySourceKind.FictionalFixture || site.OrganizationId.Value != organization ||
            plan.Channel is not (BrokerChannelKind.OptOutForm or BrokerChannelKind.OptOutEmail) ||
            site.Channels.Count(channel => channel.Kind == plan.Channel && channel.Enabled &&
                channel.Evidence?.Kind == RegistrySourceKind.FictionalFixture) != 1 ||
            !await HasEvidenceAsync(plan.Owner.Value, plan.Profile.Value, plan.Payload.Value, ct))
            return false;

        var prior = await context.Set<SyntheticPlanRow>().AsNoTracking().SingleOrDefaultAsync(row => row.AttemptId == plan.Attempt.Value, ct);
        if (prior is not null)
        {
            if (prior.SiteId != plan.Site.Value || prior.Channel != plan.Channel || prior.PayloadId != plan.Payload.Value ||
                prior.SimulateUncertainty != plan.SimulateUncertainty || prior.ProfileVersion != profile.Version)
                throw new InvalidOperationException("Synthetic plan conflict.");
            return true;
        }
        if (attempt.Status != AttemptStatus.Created) return false;
        context.Add(new SyntheticPlanRow
        {
            AttemptId = plan.Attempt.Value,
            OwnerId = plan.Owner.Value,
            ProfileId = plan.Profile.Value,
            ProfileVersion = profile.Version,
            SiteId = plan.Site.Value,
            Channel = plan.Channel,
            PayloadId = plan.Payload.Value,
            SimulateUncertainty = plan.SimulateUncertainty
        });
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<bool> QueueEventAsync(OperatorId owner, ProfileId profile, AttemptId attempt,
        SyntheticAttemptEvent evt, CancellationToken ct)
    {
        bool evidenceRequired = evt.Kind is SyntheticEventKind.NoRecord or SyntheticEventKind.Removed or
            SyntheticEventKind.Suppressed or SyntheticEventKind.Refused or SyntheticEventKind.DeliveryConfirmed or SyntheticEventKind.DeliveryNotSent;
        if (evt.Id == Guid.Empty || !Enum.IsDefined(evt.Kind) || evt.Kind == SyntheticEventKind.ActionResolved ||
            (evt.Kind != SyntheticEventKind.PendingAction && evidenceRequired != evt.Evidence.HasValue))
            throw new ArgumentException("Invalid synthetic event.");

        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var current = await LockProfileAsync(owner.Value, profile.Value, ct);
        var plan = await context.Set<SyntheticPlanRow>().AsNoTracking().SingleOrDefaultAsync(row =>
            row.AttemptId == attempt.Value && row.OwnerId == owner.Value && row.ProfileId == profile.Value, ct);
        if (plan is null || current?.Metadata().Allows(ProfileScope.Removal) != true || current.Version != plan.ProfileVersion)
            return false;

        var prior = await context.Set<SyntheticEventRow>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == evt.Id, ct);
        if (prior is not null)
        {
            if (prior.AttemptId != attempt.Value || prior.Kind != evt.Kind || prior.EvidenceId != evt.Evidence?.Value)
                throw new InvalidOperationException("Synthetic event conflict.");
            return true;
        }
        if (evt.Evidence is { } evidence && !await HasEvidenceAsync(owner.Value, profile.Value, evidence.Value, ct)) return false;
        if (!await context.Set<AttemptRow>().AnyAsync(row => row.Id == attempt.Value && row.Status != AttemptStatus.Closed, ct)) return false;
        int sequence = checked(1 + (await context.Set<SyntheticEventRow>().Where(row => row.AttemptId == attempt.Value)
            .MaxAsync(row => (int?)row.Sequence, ct) ?? 0));
        context.Add(new SyntheticEventRow
        {
            Id = evt.Id,
            AttemptId = attempt.Value,
            Sequence = sequence,
            Kind = evt.Kind,
            EvidenceId = evt.Evidence?.Value,
            QueuedAt = clock.GetUtcNow()
        });
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<SyntheticProgress> TickAsync(AttemptId attempt, CancellationToken ct)
    {
        if (await DeletionMarkers.HasAttemptAsync(context, attempt.Value, ct)) return Purged();
        try { return await TickCoreAsync(attempt, ct); }
        catch (Exception error) when (error is InvalidOperationException or DbUpdateException)
        {
            if (await DeletionMarkers.HasAttemptAsync(context, attempt.Value, ct)) return Purged();
            throw;
        }
    }

    private async Task<SyntheticProgress> TickCoreAsync(AttemptId attempt, CancellationToken ct)
    {
        var plan = await LoadPlanAsync(attempt, ct);
        var state = await ApplyAsync(plan, null, false, ct);
        if (state.Finished) return state;
        if (state.Status is AttemptStatus.Created or AttemptStatus.PolicyChecked or AttemptStatus.Prepared)
        {
            var request = new PolicyRequest(new(plan.OwnerId), new(plan.ProfileId), attempt, new(plan.SiteId),
                plan.Channel, ContactPurpose.InitialRemoval, false);
            var outbox = new LocalOutbox(context, clock, limits);
            if (state.Status != AttemptStatus.Prepared)
            {
                var decision = await new LocalPolicyJournal(context, clock, limits).EvaluateAsync(request, false, ct);
                state = await ApplyAsync(plan, decision.EligibleForSimulation ? IntentState.Pending : IntentState.Blocked, false, ct);
                if (state.Finished) return state;
            }

            var queued = await outbox.EnqueueAsync(new(request, 0, new(plan.PayloadId), plan.SimulateUncertainty), ct);
            if (queued.Id is not { } id) return await ApplyAsync(plan, IntentState.Blocked, false, ct);
            var intent = await outbox.ReserveAsync(request.Owner, request.Profile, id, ct)
                ?? throw new InvalidOperationException("Synthetic intent missing.");
            if (intent.State == IntentState.Reserved)
            {
                intent = plan.SimulateUncertainty
                    ? (await outbox.RecordSyntheticStartAsync(request.Owner, request.Profile, id, ct))!
                    : (await outbox.CompleteDryRunAsync(request.Owner, request.Profile, id, ct))!;
            }
            if (intent.State == IntentState.SyntheticInProgress)
                intent = (await outbox.RecoverAsync(request.Owner, request.Profile, id, ct))!;
            state = await ApplyAsync(plan, intent.State, false, ct);
        }

        if (state.Status == AttemptStatus.DeliveryUnknown)
        {
            // A persisted explicit reconciliation receipt, never a send or retry.
            var resolution = await context.Set<SyntheticEventRow>().AsNoTracking().Where(row =>
                row.AttemptId == plan.AttemptId && row.ProcessedAt == null &&
                (row.Kind == SyntheticEventKind.DeliveryConfirmed || row.Kind == SyntheticEventKind.DeliveryNotSent))
                .OrderBy(row => row.Sequence).FirstOrDefaultAsync(ct);
            if (resolution is not null)
            {
                var id = await context.Set<ActionIntentRow>().Where(row => row.AttemptId == plan.AttemptId && row.Slot == 0)
                    .Select(row => row.Id).SingleAsync(ct);
                var outbox = new LocalOutbox(context, clock, limits);
                var existing = await outbox.FindAsync(new(plan.OwnerId), new(plan.ProfileId), new(id), ct);
                var expected = resolution.Kind == SyntheticEventKind.DeliveryConfirmed ? IntentState.SyntheticConfirmed : IntentState.SyntheticNotSent;
                if (existing?.State == IntentState.DeliveryUnknown)
                    existing = await outbox.ReconcileSyntheticAsync(new(plan.OwnerId), new(plan.ProfileId), new(id),
                        expected == IntentState.SyntheticConfirmed, new(resolution.EvidenceId!.Value), ct);
                // Repeated activity after an committed reconciliation uses the original persisted receipt.
                if (existing?.State == expected && existing.History[^1].Evidence?.Value == resolution.EvidenceId)
                    state = await ApplyAsync(plan, expected, false, ct, resolution.Id);
            }
        }
        return state.Finished ? state : await ApplyAsync(plan, null, false, ct);
    }

    public async Task<SyntheticProgress> CancelAsync(AttemptId attempt, CancellationToken ct)
    {
        if (await DeletionMarkers.HasAttemptAsync(context, attempt.Value, ct)) return Purged();
        try { return await ApplyAsync(await LoadPlanAsync(attempt, ct), null, true, ct); }
        catch (Exception error) when (error is InvalidOperationException or DbUpdateException)
        {
            if (await DeletionMarkers.HasAttemptAsync(context, attempt.Value, ct)) return Purged();
            throw;
        }
    }

    private static SyntheticProgress Purged() => new(AttemptStatus.Closed, AttemptOutcome.Cancelled, null);

    private async Task<SyntheticPlanRow> LoadPlanAsync(AttemptId attempt, CancellationToken ct) =>
        await context.Set<SyntheticPlanRow>().AsNoTracking().SingleOrDefaultAsync(row => row.AttemptId == attempt.Value, ct)
        ?? throw new InvalidOperationException("No registered synthetic plan.");

    // Case transitions and inbox consumption are atomic; outbox transitions have their own durable transactions.
    private async Task<SyntheticProgress> ApplyAsync(SyntheticPlanRow supplied, IntentState? intent, bool cancel,
        CancellationToken ct, Guid? resolution = null)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var global = await new LocalPolicyJournal(context, clock, limits).LockGlobalAsync(ct);
        var profile = await LockProfileAsync(supplied.OwnerId, supplied.ProfileId, ct);
        var plan = await context.Set<SyntheticPlanRow>().SingleAsync(row => row.AttemptId == supplied.AttemptId, ct);
        await context.Entry(plan).ReloadAsync(ct);
        var attempt = await context.Set<AttemptRow>().SingleAsync(row => row.Id == plan.AttemptId, ct);
        await context.Entry(attempt).ReloadAsync(ct);
        var pending = await context.Set<SyntheticEventRow>().Where(row => row.AttemptId == plan.AttemptId && row.ProcessedAt == null)
            .OrderBy(row => row.Sequence).ToListAsync(ct);
        DateTimeOffset now = clock.GetUtcNow();
        if (attempt.Status != AttemptStatus.Closed)
        {
            bool cancelled = cancel || profile?.Metadata().Allows(ProfileScope.Removal) != true ||
                profile.Version != plan.ProfileVersion || pending.Any(evt => evt.Kind == SyntheticEventKind.Cancel);
            if (cancelled || intent == IntentState.Blocked)
            {
                bool uncertain = attempt.Status is AttemptStatus.DeliveryUnknown or AttemptStatus.Submitting ||
                    await context.Set<ActionIntentRow>().AnyAsync(row => row.AttemptId == attempt.Id &&
                        (row.State == IntentState.SyntheticInProgress || row.State == IntentState.DeliveryUnknown), ct);
                Close(attempt, uncertain ? AttemptOutcome.Unresolved : AttemptOutcome.Cancelled, null, now);
            }
            else
            {
                if (intent == IntentState.Pending && attempt.Status is AttemptStatus.Created or AttemptStatus.PolicyChecked)
                {
                    if (attempt.Status == AttemptStatus.Created) Advance(attempt, AttemptStatus.PolicyChecked, now);
                    Advance(attempt, AttemptStatus.Prepared, now);
                }
                if (attempt.Status == AttemptStatus.Prepared && intent is IntentState.DryRunCompleted or IntentState.DeliveryUnknown)
                {
                    Advance(attempt, AttemptStatus.Submitting, now);
                    Advance(attempt, intent == IntentState.DeliveryUnknown ? AttemptStatus.DeliveryUnknown : AttemptStatus.AwaitingResponse, now);
                    if (attempt.Status == AttemptStatus.AwaitingResponse) await SetDeadlineAsync(plan, now, ct);
                }
                if (attempt.Status == AttemptStatus.DeliveryUnknown && resolution is { } eventId &&
                    pending.SingleOrDefault(evt => evt.Id == eventId) is { } receipt)
                {
                    var evidence = new EvidenceId(receipt.EvidenceId!.Value);
                    if (intent == IntentState.SyntheticConfirmed)
                    {
                        Advance(attempt, AttemptStatus.AwaitingResponse, now, evidence);
                        await SetDeadlineAsync(plan, now, ct);
                    }
                    else if (intent == IntentState.SyntheticNotSent)
                        Close(attempt, AttemptOutcome.Unresolved, evidence, now);
                    receipt.ProcessedAt = now;
                }
                foreach (var evt in pending.Where(evt => evt.ProcessedAt == null))
                {
                    if (attempt.Status is not (AttemptStatus.AwaitingResponse or AttemptStatus.AwaitingAction or AttemptStatus.FollowUpDue))
                        break;
                    AttemptOutcome outcome = evt.Kind switch
                    {
                        SyntheticEventKind.NoRecord => AttemptOutcome.NoRecord,
                        SyntheticEventKind.Removed => AttemptOutcome.Removed,
                        SyntheticEventKind.Suppressed => AttemptOutcome.Suppressed,
                        SyntheticEventKind.Refused => AttemptOutcome.Refused,
                        _ => AttemptOutcome.None,
                    };
                    if (outcome != AttemptOutcome.None)
                        Close(attempt, outcome, new EvidenceId(evt.EvidenceId!.Value), now);
                    else if (evt.Kind == SyntheticEventKind.PendingAction)
                    {
                        await PendingActionStore.RecordEventAsync(context, plan, evt, ct);
                        if (attempt.Status == AttemptStatus.FollowUpDue) Advance(attempt, AttemptStatus.AwaitingResponse, now);
                        if (attempt.Status == AttemptStatus.AwaitingResponse) Advance(attempt, AttemptStatus.AwaitingAction, now);
                    }
                    else if (evt.Kind == SyntheticEventKind.ActionResolved && attempt.Status == AttemptStatus.AwaitingAction)
                    {
                        var organization = await context.Set<CaseRow>().Where(row => row.Id == attempt.CaseId)
                            .Select(row => row.OrganizationId).SingleAsync(ct);
                        bool blocked = global.Paused || await context.Set<PolicyPauseRow>().AnyAsync(row => row.Target == organization && row.Paused, ct) ||
                            await (from prior in context.Set<AttemptRow>()
                                   join control in context.Set<AttemptControlRow>() on prior.Id equals control.AttemptId
                                   where prior.CaseId == attempt.CaseId && (control.Stopped || control.Paused)
                                   select prior.Id).AnyAsync(ct);
                        if (blocked || !await PendingActionStore.ConsumeApprovalsAsync(context, plan, now, ct)) continue;
                        Advance(attempt, AttemptStatus.AwaitingResponse, now);
                    }
                    else if (evt.Kind is SyntheticEventKind.DeliveryConfirmed or SyntheticEventKind.DeliveryNotSent)
                        continue;
                    evt.ProcessedAt = now;
                }
                var acknowledged = await context.Set<AttemptControlRow>().Where(row => row.AttemptId == attempt.Id)
                    .Select(row => row.AcknowledgedDeadline).SingleOrDefaultAsync(ct);
                if (acknowledged > plan.DueAt) plan.DueAt = acknowledged;
                if (attempt.Status == AttemptStatus.AwaitingResponse && plan.DueAt <= now)
                    Advance(attempt, AttemptStatus.FollowUpDue, now);
            }
        }
        if (attempt.Status == AttemptStatus.Closed)
        {
            foreach (var evt in pending.Where(evt => evt.ProcessedAt == null)) evt.ProcessedAt = now;
        }
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(attempt.Status, attempt.Outcome, attempt.Status == AttemptStatus.AwaitingResponse ? plan.DueAt : null);
    }

    private async Task SetDeadlineAsync(SyntheticPlanRow plan, DateTimeOffset now, CancellationToken ct)
    {
        var site = await new BrokerRegistryRepository(context).FindSiteAsync(new(plan.SiteId), ct);
        plan.DueAt = now.AddDays(Math.Max(OutboundPolicy.ProposedWaitDays, site!.Policy.MinimumWaitDays));
    }

    private async Task<ProfileRow?> LockProfileAsync(Guid owner, Guid profile, CancellationToken ct) =>
        await context.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles WHERE "OwnerId" = {owner} AND "Id" = {profile} FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);

    private Task<bool> HasEvidenceAsync(Guid owner, Guid profile, Guid evidence, CancellationToken ct) =>
        context.Set<EvidenceRow>().AnyAsync(row => row.Id == evidence && row.OwnerId == owner &&
            row.ProfileId == profile && row.Category == EvidenceCategory.Correspondence, ct);

    private void Advance(AttemptRow attempt, AttemptStatus next, DateTimeOffset now, EvidenceId? evidence = null)
    {
        attempt.Apply(attempt.State().Advance(next, AttemptOutcome.None, evidence, now));
        CaseLifecycle.AppendHistory(context, attempt, evidence);
    }

    private void Close(AttemptRow attempt, AttemptOutcome outcome, EvidenceId? evidence, DateTimeOffset now)
    {
        attempt.Apply(attempt.State().Advance(AttemptStatus.Closed, outcome, evidence, now));
        CaseLifecycle.AppendHistory(context, attempt, evidence);
    }
}
