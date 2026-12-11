using PrivacyPipe.Application.Paperwork;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Monitoring;
using PrivacyPipe.Infrastructure.Review;

namespace PrivacyPipe.Infrastructure.Paperwork;

/// <summary>Existing durable review rows retain only metadata; render redacted drafts on demand until expiry.</summary>
public sealed class PaperworkService(PendingActionStore queue, ProfileService profiles, RecurrenceJournal recurrence, TimeProvider clock)
{
    public async Task<PaperworkDraft?> PrepareAsync(OperatorId owner, ProfileId profile, AttemptId attempt, Guid reviewId,
        PaperworkTemplate template, EvidenceId? evidence, DateTimeOffset expiresAt, CancellationToken ct)
    {
        if (!Enum.IsDefined(template) || expiresAt <= clock.GetUtcNow() || expiresAt > clock.GetUtcNow().AddDays(7) ||
            (template == PaperworkTemplate.IdentityDocumentReview && evidence is null))
            throw new ArgumentException("Invalid bounded fixture draft.");
        var action = await queue.RequestAsync(owner, profile, attempt,
            new(reviewId, template == PaperworkTemplate.RemovalRequest ? PendingActionKind.Paperwork : PendingActionKind.SensitiveDocument,
                evidence, expiresAt), ct);
        return action is null ? null : await PreviewAsync(owner, reviewId, ct);
    }

    public async Task<PaperworkDraft?> PreviewAsync(OperatorId owner, Guid reviewId, CancellationToken ct)
    {
        var action = await queue.FindAsync(owner, reviewId, ct);
        if (!Available(action)) return null;
        var profile = await profiles.GetForUseAsync(owner, action!.Notice.Profile, ProfileScope.Removal, ct);
        if (profile is null) return null;
        // Do not expose even field presence if authorization changed while the protected profile was read.
        var latest = await queue.FindAsync(owner, reviewId, ct);
        if (!Available(latest)) return null;
        return PaperworkTemplates.Render(latest!, profile.Details);
    }

    public async Task<EscalationEvidenceDraft?> EscalationAsync(OperatorId owner, ProfileId profile, BrokerOrganizationId organization,
        CancellationToken ct)
    {
        var review = await recurrence.FindAsync(owner, profile, organization, ct);
        return review is null ? null : PaperworkTemplates.Escalation(review);
    }

    private bool Available(PendingActionDetail? action) => action is not null &&
        action.Notice.Kind is PendingActionKind.Paperwork or PendingActionKind.SensitiveDocument &&
        action.Notice.ExpiresAt > clock.GetUtcNow() && action.Notice.Status != PendingActionStatus.Rejected;
}
