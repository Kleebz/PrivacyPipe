using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Retention;

namespace PrivacyPipe.Infrastructure.Policy;

/// <summary>Local, serialized simulation reservations and reason-only audit. No sender or delivery permission.</summary>
public sealed class LocalPolicyJournal(PrivacyPipeDbContext context, TimeProvider clock, PolicyLimits limits)
{
    public async Task<PolicyDecision> EvaluateAsync(PolicyRequest request, bool reserveSimulation, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var decision = await EvaluateInTransactionAsync(request, reserveSimulation, ct);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return decision.Decision();
    }

    internal async Task<PolicyDecisionRow> EvaluateInTransactionAsync(PolicyRequest request, bool reserveSimulation, CancellationToken ct, Guid? excludeReservation = null)
    {
        RegistryValidation.Slug(request.Site.Value);
        if (request.Owner.IsEmpty || request.Profile.IsEmpty || request.Attempt.Value == Guid.Empty)
            throw new ArgumentException("Opaque request identifiers are required.");
        var global = await LockGlobalAsync(ct);
        var profile = await context.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles WHERE "OwnerId" = {request.Owner.Value}
            AND "Id" = {request.Profile.Value} FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        var attempt = await context.Set<AttemptRow>().AsNoTracking().SingleOrDefaultAsync(row =>
            row.Id == request.Attempt.Value && row.OwnerId == request.Owner.Value && row.ProfileId == request.Profile.Value, ct);
        bool purged = await DeletionMarkers.HasProfileAsync(context, request.Owner.Value, request.Profile.Value, ct);
        bool authorized = !purged && profile?.Metadata().Allows(ProfileScope.Removal) == true && attempt is not null;
        string? organization = attempt is null ? null : await context.Set<CaseRow>().Where(row => row.Id == attempt.CaseId)
            .Select(row => row.OrganizationId).SingleAsync(ct);
        var site = await new BrokerRegistryRepository(context).FindSiteAsync(request.Site, ct);
        var controls = await context.Set<AttemptControlRow>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.AttemptId == request.Attempt.Value, ct);
        bool stopped = attempt is not null && await (from prior in context.Set<AttemptRow>()
                                                     join control in context.Set<AttemptControlRow>() on prior.Id equals control.AttemptId
                                                     where prior.CaseId == attempt.CaseId && control.Stopped
                                                     select control.AttemptId).AnyAsync(ct);
        var contactControls = (controls?.Controls() ?? new()) with { Stopped = stopped };
        if (controls?.ApprovalProfileVersion != profile?.Version)
            contactControls = contactControls with { InquiryApproved = false, DisclosureApproved = false };
        bool paused = await context.Set<PolicyPauseRow>().AnyAsync(row => row.Target == organization && row.Paused, ct);
        var now = clock.GetUtcNow();
        var cut = now - IdentityMatcher.MaximumEvidenceAge;
        bool fresh = authorized && await (from attachment in context.Set<CaseObservationRow>()
                                          join observation in context.Set<DiscoveryObservationRow>()
                                              on new { attachment.OwnerId, attachment.ProfileId, attachment.SiteId, attachment.ObservationId, attachment.ProfileVersion }
                                              equals new { observation.OwnerId, observation.ProfileId, observation.SiteId, observation.ObservationId, observation.ProfileVersion }
                                          where attachment.AttemptId == request.Attempt.Value && attachment.ProfileVersion == profile!.Version &&
                                              observation.Outcome == MatchOutcome.High && observation.SourceAsOf >= cut &&
                                              observation.ObservedAt <= now && observation.SourceAsOf <= observation.ObservedAt
                                          select observation.ObservationId).AnyAsync(ct);
        var reservations = context.Set<PolicyDecisionRow>().AsNoTracking().Where(row => row.Reserved && row.Id != excludeReservation);
        var attemptReservations = reservations.Where(row => row.AttemptId == request.Attempt.Value);
        var contacts = await attemptReservations.Select(row => new { row.Purpose, row.EvaluatedAt }).ToListAsync(ct);
        var daily = reservations.Where(row => row.EvaluatedAt > now.AddDays(-1));
        var facts = new PolicyFacts(authorized, site, site?.OrganizationId.Value == organization, attempt?.Status,
            fresh, global.Paused, paused, contactControls,
            contacts.Count == 0 ? null : contacts.Max(row => row.EvaluatedAt),
            contacts.Count(row => row.Purpose != ContactPurpose.Reminder), contacts.Count(row => row.Purpose == ContactPurpose.Reminder),
            await daily.CountAsync(row => row.OrganizationId == organization, ct), await daily.CountAsync(ct));
        var reason = OutboundPolicy.Evaluate(request, facts, limits, now);
        var decision = new PolicyDecisionRow
        {
            Id = Guid.NewGuid(),
            OwnerId = request.Owner.Value,
            ProfileId = request.Profile.Value,
            AttemptId = request.Attempt.Value,
            OrganizationId = organization,
            SiteId = request.Site.Value,
            Channel = request.Channel,
            Purpose = request.Purpose,
            EvaluatedAt = now,
            Reason = reason,
            DryRun = request.DryRun,
            SensitiveDisclosure = request.SensitiveDisclosure,
            Reserved = reserveSimulation && reason == PolicyReason.DryRunEligible,
        };
        if (!purged) context.Add(decision);
        return decision;
    }

    public Task<bool> IsPausedAsync(BrokerOrganizationId organization, CancellationToken ct) =>
        context.Set<PolicyPauseRow>().AsNoTracking().AnyAsync(row => row.Paused &&
            (row.Target == "" || row.Target == organization.Value), ct);

    public async Task SetPauseAsync(BrokerOrganizationId? organization, bool paused, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockGlobalAsync(ct);
        if (organization is { } org)
        {
            RegistryValidation.Slug(org.Value);
            if (!await context.Set<BrokerOrganizationRow>().AnyAsync(row => row.Id == org.Value, ct))
                throw new InvalidOperationException("Unknown organization.");
        }

        string target = organization?.Value ?? "";
        var row = await context.Set<PolicyPauseRow>().SingleOrDefaultAsync(row => row.Target == target, ct);
        if (row is null)
        {
            row = new() { Target = target };
            context.Add(row);
        }
        else
        {
            await context.Entry(row).ReloadAsync(ct);
        }

        row.Paused = paused;
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<bool> SetAttemptControlsAsync(OperatorId owner, ProfileId profile, AttemptId attempt,
        AttemptContactControls controls, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockGlobalAsync(ct);
        var authorized = await context.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles WHERE "OwnerId" = {owner.Value} AND "Id" = {profile.Value} FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        if (authorized?.Metadata().Allows(ProfileScope.Removal) != true ||
            !await context.Set<AttemptRow>().AnyAsync(row => row.Id == attempt.Value &&
                row.OwnerId == owner.Value && row.ProfileId == profile.Value, ct))
        {
            return false;
        }

        var row = await context.Set<AttemptControlRow>().SingleOrDefaultAsync(row => row.AttemptId == attempt.Value, ct);
        if (row is null)
        {
            row = new() { AttemptId = attempt.Value };
            context.Add(row);
        }
        else
        {
            await context.Entry(row).ReloadAsync(ct);
        }

        row.ApprovalProfileVersion = authorized.Version;
        row.Paused = controls.Paused;
        row.Stopped |= controls.Stopped; // A stop cannot be silently cleared by resuming a pause.
        row.InquiryApproved = controls.InquiryApproved;
        row.DisclosureApproved = controls.DisclosureApproved;
        row.AcknowledgedDeadline = controls.AcknowledgedDeadline?.ToUniversalTime();
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    internal Task<PolicyPauseRow> LockGlobalAsync(CancellationToken ct) =>
        context.Set<PolicyPauseRow>().FromSqlRaw("""
            SELECT * FROM privacypipe.policy_pauses WHERE "Target" = '' FOR UPDATE
            """).AsNoTracking().SingleAsync(ct);
}
