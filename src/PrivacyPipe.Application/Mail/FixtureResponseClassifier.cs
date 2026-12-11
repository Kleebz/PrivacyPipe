using System.Globalization;
using PrivacyPipe.Domain.Cases;

namespace PrivacyPipe.Application.Mail;

public enum FixtureResponseKind
{
    Acknowledged = 1, DeadlineAcknowledged, Removed, Suppressed, NoRecord, Refused, ActionNeeded, Ambiguous,
}

public sealed record FixtureResponseDecision(FixtureResponseKind Kind, DateTimeOffset? AcknowledgedDeadline = null);

/// <summary>Exact fictional response grammar only. It never interprets instructions, markup, links or attachments.</summary>
public static class FixtureResponseClassifier
{
    private const string DeadlinePrefix = "Synthetic fixture: request acknowledged; deadline ";
    public static FixtureResponseDecision Classify(OutlookFixtureReply reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        if (reply.HasAttachments || !reply.PlainBody)
            return new(FixtureResponseKind.ActionNeeded);
        string text = reply.PlainText?.Trim() ?? "";
        if (text.StartsWith(DeadlinePrefix, StringComparison.Ordinal) && text.EndsWith('.') &&
            DateOnly.TryParseExact(text.AsSpan(DeadlinePrefix.Length, text.Length - DeadlinePrefix.Length - 1),
                "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            var received = DateOnly.FromDateTime(reply.ReceivedAt.UtcDateTime);
            if (date >= received && date.DayNumber - received.DayNumber <= 365 && date < DateOnly.MaxValue)
            {
                // Respect the entire named day; never shorten the prior/published wait.
                return new(FixtureResponseKind.DeadlineAcknowledged,
                    new DateTimeOffset(date.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
            }
        }

        return new(text switch
        {
            "Synthetic fixture: request acknowledged." => FixtureResponseKind.Acknowledged,
            "Synthetic fixture: removal confirmed." => FixtureResponseKind.Removed,
            "Synthetic fixture: suppression confirmed." => FixtureResponseKind.Suppressed,
            "Synthetic fixture: no record found." => FixtureResponseKind.NoRecord,
            "Synthetic fixture: request refused." => FixtureResponseKind.Refused,
            "Synthetic fixture: verification required." => FixtureResponseKind.ActionNeeded,
            _ => FixtureResponseKind.Ambiguous,
        });
    }
}

public enum IncomingFixtureDisposition { Uncorrelated = 1, Unauthorized, Late, Recorded, Queued, ReviewNeeded }
public enum ResponseBatchStatus { Committed = 1, StaleOrDenied, ConflictingDuplicate }
public sealed record ResponseBatchResult(ResponseBatchStatus Status, int NewMessages = 0, int Duplicates = 0,
    IReadOnlyList<AttemptId>? WakeAttempts = null);
