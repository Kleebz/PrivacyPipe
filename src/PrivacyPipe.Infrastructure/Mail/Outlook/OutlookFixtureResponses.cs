using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Mail;
using PrivacyPipe.Application.Outbox;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Audit;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Outbox;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Mail.Outlook;

public sealed partial class OutlookFixtureProvider
{
    /// <summary>
    /// Consume a validated fixture delta page atomically with minimized evidence and ordered local inbox events.
    /// The resulting opaque attempt IDs are wake hints only. No contact, link execution or provider invocation.
    /// </summary>
    public async Task<ResponseBatchResult> ProcessPageAsync(OperatorId owner, OutlookFixturePage page, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var mailbox = await LockAsync(owner, page.Mailbox, ct);
        if (mailbox is null || !CommitPendingCursor(mailbox, page))
            return new(ResponseBatchStatus.StaleOrDenied);

        try
        {
            List<AttemptId> wake = [];
            HashSet<Guid> loadedControls = [];
            int added = 0, duplicates = 0;
            foreach (var reply in page.Messages)
            {
                string messageKey = OutlookFixtureKeys.Identity(mailbox.Id, reply.Message.Value, "incoming");
                string fingerprint = OutlookFixtureKeys.Fingerprint(mailbox.Id, reply);
                var previous = context.Set<IncomingFixtureRow>().Local.FirstOrDefault(row =>
                    row.MailboxId == mailbox.Id && row.MessageKey == messageKey) ??
                    await context.Set<IncomingFixtureRow>().AsNoTracking().SingleOrDefaultAsync(row =>
                        row.MailboxId == mailbox.Id && row.MessageKey == messageKey, ct);
                if (previous is not null)
                {
                    if (previous.Fingerprint != fingerprint)
                    {
                        // Do not advance the cursor or commit any events from this conflicting page.
                        context.ChangeTracker.Clear();
                        return new(ResponseBatchStatus.ConflictingDuplicate);
                    }
                    duplicates++;
                    continue;
                }

                var incoming = new IncomingFixtureRow
                {
                    Id = Guid.NewGuid(),
                    MailboxId = mailbox.Id,
                    MessageKey = messageKey,
                    Fingerprint = fingerprint,
                    RecordedAt = clock.GetUtcNow(),
                    Disposition = IncomingFixtureDisposition.Uncorrelated
                };
                context.Add(incoming);
                added++;
                var correlated = await CorrelateAsync(mailbox, reply, ct);
                if (correlated is null) continue;
                incoming.ActionId = correlated.ActionId;
                var intent = await context.Set<ActionIntentRow>().AsNoTracking().SingleAsync(row => row.Id == correlated.ActionId, ct);
                var profile = await context.Set<ProfileRow>().FromSqlInterpolated($"""
                    SELECT * FROM privacypipe.profiles WHERE "Id"={intent.ProfileId} AND "OwnerId"={owner.Value} FOR UPDATE
                    """).AsNoTracking().SingleOrDefaultAsync(ct);
                var plan = await context.Set<SyntheticPlanRow>().AsNoTracking().SingleOrDefaultAsync(row => row.AttemptId == intent.AttemptId, ct);
                if (intent.OwnerId != owner.Value || intent.Channel != BrokerChannelKind.OptOutEmail || !intent.SyntheticFaultExercise ||
                    plan is null || plan.OwnerId != owner.Value || plan.ProfileId != intent.ProfileId || plan.SiteId != intent.SiteId ||
                    profile?.Metadata().Allows(ProfileScope.Removal) != true || profile.Version != plan.ProfileVersion)
                {
                    incoming.Disposition = IncomingFixtureDisposition.Unauthorized;
                    continue;
                }

                var attempt = await context.Set<AttemptRow>().AsNoTracking().SingleAsync(row => row.Id == intent.AttemptId, ct);
                if (attempt.Status == AttemptStatus.Closed)
                {
                    incoming.Disposition = IncomingFixtureDisposition.Late;
                    continue;
                }

                if (intent.State is not (IntentState.SyntheticInProgress or IntentState.DeliveryUnknown or IntentState.SyntheticConfirmed))
                {
                    incoming.Disposition = IncomingFixtureDisposition.Unauthorized;
                    continue;
                }
                var decision = FixtureResponseClassifier.Classify(reply);
                incoming.Classification = decision.Kind;
                var evidence = AddMinimizedEvidence(owner, new(intent.ProfileId), incoming.Id, decision);
                incoming.EvidenceId = evidence.Value;
                incoming.Disposition = IncomingFixtureDisposition.Recorded;

                // A positively correlated fictional response is itself reconciliation evidence, not a resend.
                if (intent.State is IntentState.DeliveryUnknown or IntentState.SyntheticInProgress)
                {
                    bool pendingConfirmation = context.Set<SyntheticEventRow>().Local.Any(row =>
                        row.AttemptId == attempt.Id && row.Kind == SyntheticEventKind.DeliveryConfirmed && row.ProcessedAt == null) ||
                        await context.Set<SyntheticEventRow>().AnyAsync(row =>
                            row.AttemptId == attempt.Id && row.Kind == SyntheticEventKind.DeliveryConfirmed && row.ProcessedAt == null, ct);
                    if (!pendingConfirmation)
                        await AppendEventAsync(attempt.Id, Guid.NewGuid(), SyntheticEventKind.DeliveryConfirmed, evidence, ct);
                }

                if (decision.AcknowledgedDeadline is { } deadline)
                {
                    var control = context.Set<AttemptControlRow>().Local.FirstOrDefault(row => row.AttemptId == attempt.Id) ??
                        await context.Set<AttemptControlRow>().SingleOrDefaultAsync(row => row.AttemptId == attempt.Id, ct);
                    if (control is null)
                    {
                        control = new AttemptControlRow { AttemptId = attempt.Id, ApprovalProfileVersion = profile.Version };
                        context.Add(control);
                    }
                    else if (!loadedControls.Contains(attempt.Id) && context.Entry(control).State != EntityState.Added)
                        await context.Entry(control).ReloadAsync(ct);
                    loadedControls.Add(attempt.Id);

                    if (control.AcknowledgedDeadline is null || deadline > control.AcknowledgedDeadline)
                        control.AcknowledgedDeadline = deadline;
                }

                SyntheticEventKind? evt = decision.Kind switch
                {
                    FixtureResponseKind.Removed => SyntheticEventKind.Removed,
                    FixtureResponseKind.Suppressed => SyntheticEventKind.Suppressed,
                    FixtureResponseKind.NoRecord => SyntheticEventKind.NoRecord,
                    FixtureResponseKind.Refused => SyntheticEventKind.Refused,
                    FixtureResponseKind.ActionNeeded or FixtureResponseKind.Ambiguous => SyntheticEventKind.PendingAction,
                    _ => null,
                };
                if (evt is { } kind)
                {
                    await AppendEventAsync(attempt.Id, incoming.Id, kind, evidence, ct);
                    incoming.Disposition = kind == SyntheticEventKind.PendingAction ? IncomingFixtureDisposition.ReviewNeeded : IncomingFixtureDisposition.Queued;
                }
                var attemptId = new AttemptId(attempt.Id);
                if (!wake.Contains(attemptId)) wake.Add(attemptId);
            }

            await SaveAsync(tx, ct);
            return new(ResponseBatchStatus.Committed, added, duplicates, wake.AsReadOnly());
        }
        catch
        {
            context.ChangeTracker.Clear();
            throw;
        }
    }

    private async Task<OutlookSubmissionRow?> CorrelateAsync(OutlookMailboxRow mailbox, OutlookFixtureReply reply, CancellationToken ct)
    {
        if (reply.InReplyTo is not { Length: > 2 and <= 512 } parent || reply.ReceivedAt > clock.GetUtcNow())
            return null;
        string parentKey = OutlookFixtureKeys.Identity(mailbox.Id, parent, "receipt");
        Guid? correlation = reply.Correlation?.Value;
        var candidates = await context.Set<OutlookSubmissionRow>().AsNoTracking().Where(row =>
            row.MailboxId == mailbox.Id && row.Status == MailSubmissionStatus.Accepted &&
            (row.ReceiptMessageKey == parentKey || correlation != null && row.ActionId == correlation))
            .Take(2).ToListAsync(ct);
        if (candidates.Count != 1) return null;
        var candidate = candidates[0];
        var receipt = UnprotectReceipt(mailbox, candidate);
        // Exact message and thread plus known fictional address. The custom header, if present,
        // must agree; a subject/body/sender string alone is never enough.
        if (reply.ReceivedAt < candidate.CreatedAt || receipt.Receipt.Action.Value != candidate.ActionId ||
            receipt.Receipt.Correlation.Value != candidate.ActionId ||
            correlation != null && correlation != candidate.ActionId ||
            receipt.InternetMessageId != parent || receipt.Receipt.Thread != reply.Thread ||
            !string.Equals(receipt.Recipient, reply.Sender, StringComparison.OrdinalIgnoreCase)) return null;
        return candidate;
    }

    private EvidenceId AddMinimizedEvidence(OperatorId owner, ProfileId profile, Guid incoming, FixtureResponseDecision decision)
    {
        var id = EvidenceId.New();
        string summary = $"synthetic-response/{incoming:N}/{decision.Kind}";
        if (decision.AcknowledgedDeadline is { } deadline) summary += $"/{deadline:O}";
        byte[] bytes = Encoding.UTF8.GetBytes(summary);
        try
        {
            context.Add(new EvidenceRow
            {
                Id = id.Value,
                OwnerId = owner.Value,
                ProfileId = profile.Value,
                Category = EvidenceCategory.Correspondence,
                CreatedAt = clock.GetUtcNow(),
                ProtectedPayload = protector.ProtectEvidence(owner, profile, id.Value, bytes)
            });
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }

        AccessAudit.Add(context, clock, owner, profile, id.Value, AccessOperation.EvidenceCreate, AccessOutcome.Allowed);
        return id;
    }

    private async Task AppendEventAsync(Guid attempt, Guid eventId, SyntheticEventKind kind, EvidenceId? evidence, CancellationToken ct)
    {
        int stored = await context.Set<SyntheticEventRow>().Where(row => row.AttemptId == attempt)
            .MaxAsync(row => (int?)row.Sequence, ct) ?? 0;
        int tracked = context.Set<SyntheticEventRow>().Local.Where(row => row.AttemptId == attempt)
            .Select(row => row.Sequence).DefaultIfEmpty(0).Max();
        context.Add(new SyntheticEventRow
        {
            Id = eventId,
            AttemptId = attempt,
            Sequence = checked(Math.Max(stored, tracked) + 1),
            Kind = kind,
            EvidenceId = evidence?.Value,
            QueuedAt = clock.GetUtcNow()
        });
    }
}
