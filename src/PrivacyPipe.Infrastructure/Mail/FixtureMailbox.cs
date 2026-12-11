using System.Globalization;
using PrivacyPipe.Application.Mail;
using PrivacyPipe.Application.Outbox;

namespace PrivacyPipe.Infrastructure.Mail;

public enum FixtureSubmissionBehavior { Accepted = 1, AcceptedButUnknown, UnknownWithoutReceipt, DefinitelyNotSent }

/// <summary>Bounded local memory only. No network, credentials, real addresses, attachments or external sender.</summary>
public sealed class FixtureMailbox(TimeProvider clock, FixtureSubmissionBehavior behavior = FixtureSubmissionBehavior.Accepted)
    : IFixtureEmailProvider
{
    private const int Capacity = 256;
    private readonly object sync = new();
    private readonly Dictionary<ActionIntentId, (MailSubmissionResult Result, MailReceipt? Stored, FixtureMailRequest Request)> submissions = new();
    private readonly List<MailReadItem> inbox = [];

    public int SubmissionCount
    {
        get { lock (sync) return submissions.Count; }
    }

    public Task<MailSubmissionResult> SubmitFixtureAsync(FixtureMailRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        lock (sync)
        {
            if (!request.Recipient.EndsWith(".invalid", StringComparison.Ordinal) || request.Action.Value == Guid.Empty)
                return Task.FromResult(new MailSubmissionResult(MailSubmissionStatus.PermanentFailure));
            if (submissions.TryGetValue(request.Action, out var prior))
            {
                if (prior.Request.Recipient != request.Recipient || prior.Request.PlainText != request.PlainText)
                    return Task.FromResult(new MailSubmissionResult(MailSubmissionStatus.InvalidResult));
                return Task.FromResult(prior.Result);
            }
            if (submissions.Count >= Capacity)
                return Task.FromResult(new MailSubmissionResult(MailSubmissionStatus.DefinitelyNotSentRetryable));

            MailReceipt? receipt = behavior is FixtureSubmissionBehavior.Accepted or FixtureSubmissionBehavior.AcceptedButUnknown
                ? new(request.Action, request.Correlation, new($"fixture-message-{Guid.NewGuid():N}"), new($"fixture-thread-{Guid.NewGuid():N}")) : null;
            var result = behavior switch
            {
                FixtureSubmissionBehavior.Accepted => new MailSubmissionResult(MailSubmissionStatus.Accepted, receipt),
                FixtureSubmissionBehavior.AcceptedButUnknown or FixtureSubmissionBehavior.UnknownWithoutReceipt =>
                    new(MailSubmissionStatus.DeliveryUnknown),
                FixtureSubmissionBehavior.DefinitelyNotSent => new(MailSubmissionStatus.DefinitelyNotSentRetryable),
                _ => new(MailSubmissionStatus.PermanentFailure),
            };
            submissions.Add(request.Action, (result, receipt, request));
            return Task.FromResult(result);
        }
    }

    public Task<MailSubmissionResult> LookupFixtureAsync(ActionIntentId action, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (sync)
        {
            return Task.FromResult(submissions.TryGetValue(action, out var entry) && entry.Stored is { } receipt
                ? new MailSubmissionResult(MailSubmissionStatus.Accepted, receipt)
                : new(MailSubmissionStatus.DeliveryUnknown));
        }
    }

    public MailReadItem AddNoRecordFixture(ActionIntentId action)
    {
        lock (sync)
        {
            if (!submissions.TryGetValue(action, out var entry) || entry.Stored is not { } receipt || inbox.Count >= Capacity)
                throw new InvalidOperationException("No known fixture receipt or mailbox capacity exhausted.");
            var reply = new MailReadItem(new($"fixture-reply-{Guid.NewGuid():N}"), receipt.Thread,
                receipt.Message, receipt.Correlation, clock.GetUtcNow(), "Synthetic fixture: no record found.");
            inbox.Add(reply);
            return reply;
        }
    }

    public void ReplayFixture(ProviderMessageId message)
    {
        lock (sync)
        {
            if (inbox.Count >= Capacity) throw new InvalidOperationException("Fixture mailbox capacity exhausted.");
            var existing = inbox.FirstOrDefault(item => item.Message == message)
                ?? throw new InvalidOperationException("Unknown fixture message.");
            inbox.Add(existing);
        }
    }

    public Task<MailReadResult> ReadFixturesAsync(MailCursor? cursor, int maximum, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (sync)
        {
            int offset = 0;
            if (maximum is < 1 or > 50 || cursor is { } value &&
                (!int.TryParse(value.Value, NumberStyles.None, CultureInfo.InvariantCulture, out offset) ||
                offset < 0 || offset > inbox.Count))
                return Task.FromResult(new MailReadResult(MailReadStatus.InvalidCursor));
            var page = inbox.Skip(offset).Take(maximum).ToArray();
            int next = offset + page.Length;
            return Task.FromResult(new MailReadResult(MailReadStatus.Success, Array.AsReadOnly(page),
                new(next.ToString(CultureInfo.InvariantCulture)), next < inbox.Count));
        }
    }
}
