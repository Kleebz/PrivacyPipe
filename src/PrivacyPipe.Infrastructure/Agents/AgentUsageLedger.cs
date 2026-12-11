using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Agents;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Review;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Agents;

/// <summary>Conservative rolling local call reservations; no external credentials or agent execution.</summary>
public sealed class AgentUsageLedger(PrivacyPipeDbContext db, TimeProvider clock) : IAgentAnalysisLedger
{
    public async Task<AgentReservation> ReserveAsync(OperatorId owner, ProfileId profile, AttemptId attempt, Guid request,
        AgentAnalysisKind kind, AgentLimits limits, CancellationToken ct)
    {
        if (request == Guid.Empty || !Enum.IsDefined(kind)) throw new ArgumentException("Invalid local analysis request.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var global = await new LocalPolicyJournal(db, clock, new()).LockGlobalAsync(ct);
        var check = await CheckAsync(owner, profile, attempt, global.Paused, ct);
        if (check is null) return new(new(AgentAnalysisStatus.Denied));
        var plan = check.Value.Plan;
        var prior = await db.Set<AgentUsageRow>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == request, ct);
        if (prior is not null)
        {
            var matches = prior.OwnerId == owner.Value && prior.ProfileId == profile.Value && prior.AttemptId == attempt.Value &&
                prior.ProfileVersion == plan.ProfileVersion && prior.Kind == kind;
            return new(matches ? prior.Result() : new(AgentAnalysisStatus.Denied));
        }

        var now = clock.GetUtcNow();
        var recent = db.Set<AgentUsageRow>().Where(row => row.Reserved && row.RequestedAt > now.AddDays(-1));
        bool budget = await recent.CountAsync(row => row.OwnerId == owner.Value && row.ProfileId == profile.Value, ct) < limits.PerProfileDaily &&
            await recent.CountAsync(ct) < limits.GlobalDaily;
        var row = new AgentUsageRow
        {
            Id = request,
            OwnerId = owner.Value,
            ProfileId = profile.Value,
            ProfileVersion = plan.ProfileVersion,
            AttemptId = attempt.Value,
            Kind = kind,
            RequestedAt = now,
            Reserved = budget,
            Status = budget ? AgentAnalysisStatus.Reserved : AgentAnalysisStatus.BudgetExhausted,
            CompletedAt = budget ? null : now
        };
        db.Add(row);
        AgentInput? input = null;
        if (!budget)
        {
            await PendingActionStore.RecordFixtureReviewLockedAsync(db, plan, PendingActionKind.AgentAnalysisReview, now, ct);
        }
        else
        {
            var evidence = from attachment in db.Set<CaseObservationRow>().AsNoTracking()
                           join finding in db.Set<DiscoveryObservationRow>().AsNoTracking()
                               on new { attachment.OwnerId, attachment.ProfileId, attachment.SiteId, attachment.ObservationId, attachment.ProfileVersion }
                               equals new { finding.OwnerId, finding.ProfileId, finding.SiteId, finding.ObservationId, finding.ProfileVersion }
                           where attachment.AttemptId == attempt.Value && attachment.OwnerId == owner.Value && attachment.ProfileId == profile.Value &&
                               attachment.ProfileVersion == plan.ProfileVersion
                           select finding.Outcome;
            input = new(kind, check.Value.Attempt.Status,
                Math.Min(1000, await evidence.CountAsync(value => value == MatchOutcome.High, ct)),
                Math.Min(1000, await evidence.CountAsync(value => value == MatchOutcome.Ambiguous, ct)));
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(row.Result(), input);
    }

    public async Task<AgentAnalysisResult> CompleteAsync(OperatorId owner, ProfileId profile, Guid request,
        AgentAnalysisResult result, CancellationToken ct)
    {
        if (result.Status is not (AgentAnalysisStatus.Advisory or AgentAnalysisStatus.InvalidOutput or AgentAnalysisStatus.Unavailable or
            AgentAnalysisStatus.TimedOut or AgentAnalysisStatus.Cancelled or AgentAnalysisStatus.ProviderQuota) ||
            (result.Status == AgentAnalysisStatus.Advisory) != (result.Proposal is not null) ||
            result.Usage is { IsValid: false })
            throw new ArgumentException("Invalid completed analysis.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var global = await new LocalPolicyJournal(db, clock, new()).LockGlobalAsync(ct);
        var initial = await db.Set<AgentUsageRow>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == request &&
            row.OwnerId == owner.Value && row.ProfileId == profile.Value, ct);
        if (initial is null) return new(AgentAnalysisStatus.Denied);
        var check = await CheckAsync(owner, profile, new(initial.AttemptId), global.Paused, ct);
        if (check is null || check.Value.Plan.ProfileVersion != initial.ProfileVersion)
            return new(AgentAnalysisStatus.Denied);
        var row = await db.Set<AgentUsageRow>().SingleAsync(row => row.Id == request, ct);
        await db.Entry(row).ReloadAsync(ct);
        if (row.Status != AgentAnalysisStatus.Reserved) return row.Result();

        if (result.Proposal is { } proposal && !AgentOutputValidation.Valid(row.Kind, proposal))
            result = new(AgentAnalysisStatus.InvalidOutput, Usage: result.Usage);
        row.Status = result.Status;
        row.Recommendation = result.Proposal?.Recommendation;
        row.Reason = result.Proposal?.Reason;
        row.InputTokens = result.Usage?.Input;
        row.CachedInputTokens = result.Usage?.CachedInput;
        row.OutputTokens = result.Usage?.Output;
        row.ReasoningOutputTokens = result.Usage?.ReasoningOutput;
        row.CompletedAt = clock.GetUtcNow();
        if (result.Status != AgentAnalysisStatus.Advisory && result.Status != AgentAnalysisStatus.Cancelled)
            await PendingActionStore.RecordFixtureReviewLockedAsync(db, check.Value.Plan, PendingActionKind.AgentAnalysisReview, row.CompletedAt.Value, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return row.Result();
    }

    private async Task<(SyntheticPlanRow Plan, AttemptRow Attempt)?> CheckAsync(OperatorId owner, ProfileId profile,
        AttemptId attempt, bool paused, CancellationToken ct)
    {
        if (paused) return null;
        var current = await db.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles WHERE "OwnerId"={owner.Value} AND "Id"={profile.Value} FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        var plan = await db.Set<SyntheticPlanRow>().AsNoTracking().SingleOrDefaultAsync(row => row.OwnerId == owner.Value &&
            row.ProfileId == profile.Value && row.AttemptId == attempt.Value, ct);
        if (current?.Metadata().Allows(ProfileScope.Removal) != true || plan is null || plan.ProfileVersion != current.Version) return null;
        var row = await db.Set<AttemptRow>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == attempt.Value &&
            (item.Status == AttemptStatus.AwaitingResponse || item.Status == AttemptStatus.AwaitingAction || item.Status == AttemptStatus.FollowUpDue), ct);
        var site = await new BrokerRegistryRepository(db).FindSiteAsync(new(plan.SiteId), ct);
        if (row is null || site?.RelationshipEvidence.Kind != RegistrySourceKind.FictionalFixture || !site.Policy.Reviewed ||
            site.Channels.Count(c => c.Enabled && c.Kind == plan.Channel && c.Evidence?.Kind == RegistrySourceKind.FictionalFixture) != 1 ||
            await db.Set<PolicyPauseRow>().AnyAsync(item => item.Target == site.OrganizationId.Value && item.Paused, ct) ||
            await (from prior in db.Set<AttemptRow>()
                   join control in db.Set<AttemptControlRow>() on prior.Id equals control.AttemptId
                   where prior.CaseId == row.CaseId && (control.Stopped || control.Paused)
                   select prior.Id).AnyAsync(ct))
            return null;
        return (plan, row);
    }
}
