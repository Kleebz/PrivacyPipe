using PrivacyPipe.Application.Monitoring;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Paperwork;

public enum PaperworkTemplate { RemovalRequest = 1, IdentityDocumentReview }
public enum PaperworkField { Name = 1, ReplyEmail, Signature, IdentityDocument }
public enum FieldReadiness { AvailableRedacted = 1, Missing, ManualApprovalRequired }
public sealed record DraftField(PaperworkField Field, FieldReadiness Readiness);

/// <summary>Redacted, non-submittable preview. Never includes actual identity fields or document contents.</summary>
public sealed record PaperworkDraft(Guid ReviewId, PaperworkTemplate Template, string Preview,
    IReadOnlyList<DraftField> Fields, EvidenceId? Evidence, DateTimeOffset ExpiresAt, PendingActionStatus ReviewStatus);

public sealed record EscalationEvidenceDraft(CaseId Case, BrokerOrganizationId Organization, int IncidentCount,
    string ReviewNote, IReadOnlyList<RecurrenceIncident> Evidence);

public static class PaperworkTemplates
{
    public static PaperworkDraft Render(PendingActionDetail action, ProfileDetails profile)
    {
        if (action.Notice.Kind is not (PendingActionKind.Paperwork or PendingActionKind.SensitiveDocument))
            throw new ArgumentException("Not a paperwork review.");
        var template = action.Notice.Kind == PendingActionKind.Paperwork ? PaperworkTemplate.RemovalRequest : PaperworkTemplate.IdentityDocumentReview;
        List<DraftField> fields =
        [
            new(PaperworkField.Name, FieldReadiness.AvailableRedacted),
            new(PaperworkField.ReplyEmail, profile.Email is null ? FieldReadiness.Missing : FieldReadiness.AvailableRedacted),
            new(PaperworkField.Signature, FieldReadiness.ManualApprovalRequired)
        ];
        if (template == PaperworkTemplate.IdentityDocumentReview)
            fields.Add(new(PaperworkField.IdentityDocument, action.Evidence is null ? FieldReadiness.Missing : FieldReadiness.ManualApprovalRequired));

        const string request = "FICTIONAL DRAFT — for operator review only. Please review the request to remove the referenced listing. " +
            "Name: [redacted]. Reply email: [redacted or missing]. Signature: [manual, not supplied]. No statement of legal entitlement.";
        const string verification = "FICTIONAL DOCUMENT REVIEW — no document included. Name: [redacted]. Reply email: [redacted or missing]. " +
            "Signature: [manual, not supplied]. Identity verification reference: [requires explicit exact-destination approval].";
        return new(action.Notice.Id, template, template == PaperworkTemplate.RemovalRequest ? request : verification,
            fields.AsReadOnly(), action.Evidence, action.Notice.ExpiresAt, action.Notice.Status);
    }

    public static EscalationEvidenceDraft? Escalation(RecurrenceReview review)
    {
        if (review.Flag != RecurrenceFlag.EscalationReview || review.Count == 0 || review.Count != review.Incidents.Count)
            return null;
        const string note = "Fictional verified recurrence history prepared for human review. The evidence pointers record prior absence " +
            "and later observations. They do not establish unlawful conduct or fault. No complaint or contact has been submitted.";
        return new(review.Case, review.Organization, review.Count, note, review.Incidents.TakeLast(100).ToArray());
    }
}
