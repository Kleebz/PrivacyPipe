using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Outbox;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Policy;

namespace PrivacyPipe.Infrastructure.Outbox;

/// <summary>
/// Durable local intent journal. No transport, endpoint invocation, payload retrieval or sender.
/// Synthetic fault exercises record explicitly supplied fictional state changes only.
/// </summary>
public sealed class LocalOutbox(PrivacyPipeDbContext context, TimeProvider clock, PolicyLimits limits)
{
    private readonly LocalPolicyJournal policy = new(context, clock, limits);

    public async Task<IntentResult> EnqueueAsync(IntentRequest request, CancellationToken ct)
    {
        var proposed = request.Policy;
        if (request.Payload.IsEmpty || (proposed.Purpose == ContactPurpose.Reminder
            ? request.Slot is not (1 or 2) : request.Slot != 0))
            throw new ArgumentException("Invalid logical action slot or evidence reference.");

        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        try
        {
            await policy.LockGlobalAsync(ct);
            var existing = await context.Set<ActionIntentRow>().AsNoTracking().SingleOrDefaultAsync(row =>
                row.OwnerId == proposed.Owner.Value && row.ProfileId == proposed.Profile.Value &&
                row.AttemptId == proposed.Attempt.Value && row.Slot == request.Slot, ct);
            if (existing is not null)
            {
                if (existing.Policy() != proposed || existing.PayloadId != request.Payload.Value ||
                    existing.SyntheticFaultExercise != request.SyntheticFaultExercise)
                    throw new InvalidOperationException("Logical action already has a different intent.");
                var previous = await context.Set<PolicyDecisionRow>().AsNoTracking().SingleAsync(row => row.Id == existing.PolicyDecisionId, ct);
                return new(new(existing.Id), previous.Reason);
            }

            var decision = await policy.EvaluateInTransactionAsync(proposed, false, ct);
            if (decision.Reason != PolicyReason.DryRunEligible)
            {
                await context.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return new(null, decision.Reason);
            }

            await RequireEvidenceAsync(proposed.Owner, proposed.Profile, request.Payload, ct);
            var intent = new ActionIntentRow
            {
                Id = Guid.NewGuid(),
                OwnerId = proposed.Owner.Value,
                ProfileId = proposed.Profile.Value,
                AttemptId = proposed.Attempt.Value,
                SiteId = proposed.Site.Value,
                Channel = proposed.Channel,
                Purpose = proposed.Purpose,
                Slot = request.Slot,
                SensitiveDisclosure = proposed.SensitiveDisclosure,
                SyntheticFaultExercise = request.SyntheticFaultExercise,
                PayloadId = request.Payload.Value,
                PolicyDecisionId = decision.Id,
                State = IntentState.Pending,
                Revision = 1,
                UpdatedAt = clock.GetUtcNow(),
            };
            context.Add(intent);
            AddEvent(intent, null);
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return new(new(intent.Id), decision.Reason);
        }
        catch
        {
            context.ChangeTracker.Clear();
            throw;
        }
    }

    public Task<IntentView?> ReserveAsync(OperatorId owner, ProfileId profile, ActionIntentId id, CancellationToken ct) =>
        MutateAsync(owner, profile, id, async row =>
        {
            if (row.State != IntentState.Pending) return;
            if (row.Slot > 0 && !await context.Set<ActionIntentRow>().AnyAsync(previous =>
                previous.AttemptId == row.AttemptId && previous.Slot == row.Slot - 1 &&
                (previous.State == IntentState.DryRunCompleted || previous.State == IntentState.SyntheticConfirmed), ct))
                throw new InvalidOperationException("Previous logical action is not complete.");

            var decision = await policy.EvaluateInTransactionAsync(row.Policy(), true, ct);
            row.PolicyDecisionId = decision.Id;
            if (decision.Reason == PolicyReason.DryRunEligible)
            {
                row.ReservationId = decision.Id;
                Transition(row, IntentState.Reserved);
            }
            else
            {
                Transition(row, IntentState.Blocked);
            }
        }, ct);

    public Task<IntentView?> CompleteDryRunAsync(OperatorId owner, ProfileId profile, ActionIntentId id, CancellationToken ct) =>
        MutateAsync(owner, profile, id, async row =>
        {
            if (row.State == IntentState.DryRunCompleted || row.State == IntentState.Blocked) return;
            if (row.State != IntentState.Reserved || row.SyntheticFaultExercise)
                throw new InvalidOperationException("Intent is not a reserved ordinary dry run.");
            var decision = await policy.EvaluateInTransactionAsync(row.Policy(), false, ct, row.ReservationId);
            row.PolicyDecisionId = decision.Id;
            Transition(row, decision.Reason == PolicyReason.DryRunEligible ? IntentState.DryRunCompleted : IntentState.Blocked);
        }, ct);

    public Task<IntentView?> RecordSyntheticStartAsync(OperatorId owner, ProfileId profile, ActionIntentId id, CancellationToken ct) =>
        MutateAsync(owner, profile, id, async row =>
        {
            // A potential-effect marker must be committed before a fictional outcome can be recorded.
            if (row.State != IntentState.Reserved || !row.SyntheticFaultExercise)
                throw new InvalidOperationException("Intent is not a reserved synthetic fault exercise.");
            var decision = await policy.EvaluateInTransactionAsync(row.Policy(), false, ct, row.ReservationId);
            row.PolicyDecisionId = decision.Id;
            Transition(row, decision.Reason == PolicyReason.DryRunEligible ? IntentState.SyntheticInProgress : IntentState.Blocked);
        }, ct);

    public Task<IntentView?> RecoverAsync(OperatorId owner, ProfileId profile, ActionIntentId id, CancellationToken ct) =>
        MutateAsync(owner, profile, id, row =>
        {
            // Pending/reserved work is known pre-effect. An interrupted potential effect is never retried.
            if (row.State == IntentState.SyntheticInProgress) Transition(row, IntentState.DeliveryUnknown);
            return Task.CompletedTask;
        }, ct);

    public Task<IntentView?> ReconcileSyntheticAsync(OperatorId owner, ProfileId profile, ActionIntentId id,
        bool confirmed, EvidenceId evidence, CancellationToken ct) =>
        MutateAsync(owner, profile, id, async row =>
        {
            if (row.State is not (IntentState.SyntheticInProgress or IntentState.DeliveryUnknown) || !row.SyntheticFaultExercise)
                throw new InvalidOperationException("No unresolved synthetic effect.");
            await RequireEvidenceAsync(owner, profile, evidence, ct);
            Transition(row, confirmed ? IntentState.SyntheticConfirmed : IntentState.SyntheticNotSent, evidence);
        }, ct);

    public async Task<IntentView?> FindAsync(OperatorId owner, ProfileId profile, ActionIntentId id, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var row = await context.Set<ActionIntentRow>().AsNoTracking().SingleOrDefaultAsync(row =>
            row.Id == id.Value && row.OwnerId == owner.Value && row.ProfileId == profile.Value, ct);
        return row is null ? null : await ViewAsync(row, ct);
    }

    private async Task<IntentView?> MutateAsync(OperatorId owner, ProfileId profile, ActionIntentId id,
        Func<ActionIntentRow, Task> mutate, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        try
        {
            await policy.LockGlobalAsync(ct);
            var row = await context.Set<ActionIntentRow>().SingleOrDefaultAsync(row =>
                row.Id == id.Value && row.OwnerId == owner.Value && row.ProfileId == profile.Value, ct);
            if (row is null) return null;
            await context.Entry(row).ReloadAsync(ct);
            await mutate(row);
            await context.SaveChangesAsync(ct);
            var view = await ViewAsync(row, ct);
            await transaction.CommitAsync(ct);
            return view;
        }
        catch
        {
            context.ChangeTracker.Clear();
            throw;
        }
    }

    private async Task<IntentView> ViewAsync(ActionIntentRow row, CancellationToken ct)
    {
        var events = await context.Set<IntentEventRow>().AsNoTracking().Where(item => item.IntentId == row.Id)
            .OrderBy(item => item.Revision).ToListAsync(ct);
        return new(new(row.Id), row.Slot, row.State, row.Revision,
            events.Select(item => new IntentEvent(item.Revision, item.State, item.OccurredAt,
                item.PolicyDecisionId, item.EvidenceId is { } evidence ? new EvidenceId(evidence) : null)).ToArray());
    }

    private async Task RequireEvidenceAsync(OperatorId owner, ProfileId profile, EvidenceId evidence, CancellationToken ct)
    {
        if (evidence.IsEmpty || !await context.Set<EvidenceRow>().AnyAsync(row => row.Id == evidence.Value &&
            row.OwnerId == owner.Value && row.ProfileId == profile.Value && row.Category == EvidenceCategory.Correspondence, ct))
            throw new InvalidOperationException("Scoped protected correspondence evidence required.");
    }

    private void Transition(ActionIntentRow row, IntentState state, EvidenceId? evidence = null)
    {
        DateTimeOffset now = clock.GetUtcNow();
        if (now < row.UpdatedAt) throw new InvalidOperationException("Intent clock moved backwards.");
        row.UpdatedAt = now;
        row.State = state;
        row.Revision = checked(row.Revision + 1);
        AddEvent(row, evidence);
    }

    private void AddEvent(ActionIntentRow row, EvidenceId? evidence) =>
        context.Add(new IntentEventRow
        {
            IntentId = row.Id,
            Revision = row.Revision,
            State = row.State,
            OccurredAt = row.UpdatedAt,
            PolicyDecisionId = row.PolicyDecisionId,
            EvidenceId = evidence?.Value
        });
}
