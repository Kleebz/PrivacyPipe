using System.Security.Cryptography;
using System.Text.Json;
using PrivacyPipe.Application.Outbox;
using PrivacyPipe.Domain.Brokers;

namespace PrivacyPipe.Application.Mail;

public readonly record struct MailCorrelationId(Guid Value);
public readonly record struct ProviderMessageId(string Value)
{
    public override string ToString() => "[redacted message id]";
}
public readonly record struct ProviderThreadId(string Value)
{
    public override string ToString() => "[redacted thread id]";
}
public readonly record struct MailCursor(string Value)
{
    public override string ToString() => "[redacted cursor]";
}

public sealed class FixtureMailRequest
{
    private FixtureMailRequest(ActionIntentId action, string recipient)
    {
        Action = action;
        Correlation = new(action.Value);
        Recipient = recipient;
        Subject = "PrivacyPipe synthetic request";
        PlainText = $"Synthetic test only. Please simulate the standard privacy request process. Reference: {Correlation.Value:N}. No personal data or attachments.";
    }

    public ActionIntentId Action { get; }
    public MailCorrelationId Correlation { get; }
    public string Recipient { get; }
    public string Subject { get; }
    public string PlainText { get; }

    /// <summary>Build a fixed synthetic template from an explicitly reviewed fictional email channel.</summary>
    public static FixtureMailRequest Prepare(ActionIntentId action, BrokerSite site)
    {
        ArgumentNullException.ThrowIfNull(site);
        var channels = site.Channels.Where(channel => channel.Kind == BrokerChannelKind.OptOutEmail &&
            channel.Enabled && channel.Evidence?.Kind == RegistrySourceKind.FictionalFixture).ToArray();
        if (action.Value == Guid.Empty || site.RelationshipEvidence.Kind != RegistrySourceKind.FictionalFixture ||
            !site.Policy.Reviewed || channels.Length != 1 ||
            channels[0].Destination is not { Scheme: "mailto" } destination ||
            !destination.OriginalString.EndsWith(".invalid", StringComparison.Ordinal))
        {
            throw new ArgumentException("Reviewed fictional email channel required.");
        }

        return new(action, destination.OriginalString[7..]);
    }

    public override string ToString() => "FixtureMailRequest [redacted]";
}

public enum MailSubmissionStatus
{
    Accepted = 1, DefinitelyNotSentRetryable, PermanentFailure, DeliveryUnknown,
    ReauthorizationRequired, DryRunBlocked, InvalidResult, AcceptedAwaitingReceipt,
}

public sealed record MailReceipt(ActionIntentId Action, MailCorrelationId Correlation,
    ProviderMessageId Message, ProviderThreadId Thread);
public sealed record MailSubmissionResult(MailSubmissionStatus Status, MailReceipt? Receipt = null);

public enum MailReadStatus { Success = 1, RetryableFailure, PermanentFailure, ReauthorizationRequired, InvalidCursor, InvalidResult }

/// <summary>Transient untrusted text. Not a workflow payload or trusted response classification.</summary>
public sealed record MailReadItem(ProviderMessageId Message, ProviderThreadId Thread, ProviderMessageId ReplyTo,
    MailCorrelationId Correlation, DateTimeOffset ReceivedAt, string PlainText)
{
    public override string ToString() => "MailReadItem [redacted]";
}

public sealed record MailReadResult(MailReadStatus Status, IReadOnlyList<MailReadItem>? Messages = null,
    MailCursor? NextCursor = null, bool HasMore = false);

/// <summary>Provider seam for explicitly fictional fixture traffic only. No live transport implementation.</summary>
public interface IFixtureEmailProvider
{
    Task<MailSubmissionResult> SubmitFixtureAsync(FixtureMailRequest request, CancellationToken ct);
    Task<MailSubmissionResult> LookupFixtureAsync(ActionIntentId action, CancellationToken ct);
    Task<MailReadResult> ReadFixturesAsync(MailCursor? cursor, int maximum, CancellationToken ct);
}

/// <summary>Validates untrusted provider shapes, never grants live dispatch authority or retries a submission.</summary>
public sealed class FixtureEmailPort(IFixtureEmailProvider provider)
{
    public Task<MailSubmissionResult> SubmitAsync(FixtureMailRequest request, CancellationToken ct, bool dryRun = true)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        return dryRun ? Task.FromResult(new MailSubmissionResult(MailSubmissionStatus.DryRunBlocked)) :
            SubmitFixtureAsync(request, ct);
    }

    private async Task<MailSubmissionResult> SubmitFixtureAsync(FixtureMailRequest request, CancellationToken ct)
    {
        // An exception after calling a provider cannot prove that nothing happened.
        try
        {
            return ValidateSubmission(await provider.SubmitFixtureAsync(request, ct), request.Action);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new(MailSubmissionStatus.DeliveryUnknown);
        }
        catch (Exception)
        {
            return new(MailSubmissionStatus.DeliveryUnknown);
        }
    }

    public async Task<MailSubmissionResult> LookupAsync(ActionIntentId action, CancellationToken ct)
    {
        if (action.Value == Guid.Empty) throw new ArgumentException("Opaque action ID required.");
        ct.ThrowIfCancellationRequested();
        try
        {
            var result = ValidateSubmission(await provider.LookupFixtureAsync(action, ct), action);
            // Absence of a provider receipt is not proof that a previous submission did not happen.
            return result.Status is MailSubmissionStatus.DefinitelyNotSentRetryable or MailSubmissionStatus.PermanentFailure
                ? new(MailSubmissionStatus.DeliveryUnknown) : result;
        }
        catch (Exception)
        {
            return new(MailSubmissionStatus.DeliveryUnknown);
        }
    }

    internal static MailSubmissionResult ValidateSubmission(MailSubmissionResult? result, ActionIntentId action)
    {
        if (result is null || !Enum.IsDefined(result.Status) ||
            (result.Status == MailSubmissionStatus.Accepted) != (result.Receipt is not null) ||
            result.Receipt is { } receipt && (receipt.Action != action || receipt.Correlation.Value != action.Value ||
                !ValidToken(receipt.Message.Value) || !ValidToken(receipt.Thread.Value)))
            return new(MailSubmissionStatus.InvalidResult);
        return result;
    }

    internal static bool ValidToken(string? value) =>
        value is { Length: > 0 and <= 512 } && !value.Any(ch => char.IsControl(ch) || char.IsWhiteSpace(ch));
}

/// <summary>Bounded in-memory cursor/dedup session for local fake contract testing; not a durable inbox.</summary>
public sealed class FixtureMailboxReader(IFixtureEmailProvider provider) : IDisposable
{
    private const int MaximumSeen = 4096;
    private readonly Dictionary<ProviderMessageId, string> seen = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    public MailCursor? Cursor { get; private set; }

    public async Task<MailReadResult> ReadAsync(int maximum, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximum, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximum, 50);
        await gate.WaitAsync(ct);
        try
        {
            MailReadResult? page;
            try
            {
                page = await provider.ReadFixturesAsync(Cursor, maximum, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                return new(MailReadStatus.RetryableFailure);
            }

            if (page is null || !Enum.IsDefined(page.Status))
                return new(MailReadStatus.InvalidResult);
            if (page.Status != MailReadStatus.Success)
                return page.Messages is null && page.NextCursor is null && !page.HasMore ? page : new(MailReadStatus.InvalidResult);
            if (page.Messages is null || page.Messages.Count > maximum ||
                page.NextCursor is not { } next || !FixtureEmailPort.ValidToken(next.Value) ||
                (page.Messages.Count > 0 || page.HasMore) && next == Cursor ||
                page.HasMore && page.Messages.Count == 0)
                return new(MailReadStatus.InvalidResult);

            Dictionary<ProviderMessageId, string> additions = new();
            List<MailReadItem> items = [];
            foreach (var item in page.Messages)
            {
                if (item is null || !FixtureEmailPort.ValidToken(item.Message.Value) ||
                    !FixtureEmailPort.ValidToken(item.Thread.Value) || !FixtureEmailPort.ValidToken(item.ReplyTo.Value) ||
                    item.Correlation.Value == Guid.Empty || item.ReceivedAt == default ||
                    item.PlainText is null || item.PlainText.Length > 4096)
                    return new(MailReadStatus.InvalidResult);

                // Store a fingerprint only; raw message text is not kept in the dedup index.
                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(item);
                string fingerprint;
                try
                {
                    fingerprint = Convert.ToHexString(SHA256.HashData(bytes));
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(bytes);
                }
                if (seen.TryGetValue(item.Message, out var prior) || additions.TryGetValue(item.Message, out prior))
                {
                    if (prior != fingerprint) return new(MailReadStatus.InvalidResult);
                }
                else
                {
                    additions.Add(item.Message, fingerprint);
                    items.Add(item);
                }
            }
            if (seen.Count + additions.Count > MaximumSeen) return new(MailReadStatus.InvalidResult);
            foreach (var pair in additions) seen.Add(pair.Key, pair.Value);
            Cursor = next;
            return new(MailReadStatus.Success, items.AsReadOnly(), next, page.HasMore);
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose() => gate.Dispose();
}
