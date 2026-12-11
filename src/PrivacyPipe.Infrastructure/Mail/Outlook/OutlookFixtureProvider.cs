using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Mail;
using PrivacyPipe.Application.Outbox;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Outbox;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Mail.Outlook;

/// <summary>Mocked delegated Outlook integration. No HTTP client, endpoint invocation or real credential support.</summary>
public sealed partial class OutlookFixtureProvider(PrivacyPipeDbContext context, AuthenticatedPayloadProtector protector,
    IOutlookFixtureAuthority authority, IOutlookFixtureTransport transport, TimeProvider clock)
{
    public async Task<MailboxId> RegisterAsync(OperatorId owner, OutlookDelegatedConfiguration configuration,
        bool dedicatedMailboxConfirmed, CancellationToken ct)
    {
        if (owner.IsEmpty || !dedicatedMailboxConfirmed) throw new ArgumentException("Explicit fixture mailbox consent required.");
        var row = new OutlookMailboxRow
        {
            Id = Guid.NewGuid(),
            OwnerId = owner.Value,
            ClientId = configuration.ClientId,
            FixtureAccountId = configuration.DedicatedFixtureAccount,
            Kind = configuration.Kind,
            State = MailboxState.MissingCredentials,
            UpdatedAt = clock.GetUtcNow(),
        };
        context.Add(row);
        await context.SaveChangesAsync(ct);
        return new(row.Id);
    }

    public async Task<MailboxStatus?> StatusAsync(OperatorId owner, MailboxId mailbox, CancellationToken ct) =>
        (await context.Set<OutlookMailboxRow>().AsNoTracking().SingleOrDefaultAsync(row =>
            row.Id == mailbox.Value && row.OwnerId == owner.Value, ct))?.Status();

    public async Task<MailboxStatus?> AuthorizeFixtureAsync(OperatorId owner, MailboxId mailbox, bool confirmed, CancellationToken ct)
    {
        if (!confirmed) throw new ArgumentException("Explicit fixture authorization required.");
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var row = await LockAsync(owner, mailbox, ct);
        if (row is null) return null;
        FixtureOAuthResult result;
        try
        {
            result = await authority.AcquireInteractiveFixtureAsync(row.Configuration(), ct).WaitAsync(TimeSpan.FromSeconds(10), ct);
        }
        catch (Exception)
        {
            result = new(FixtureOAuthStatus.TemporarilyUnavailable);
        }

        ApplyTokenResult(row, result, interactive: true);
        await SaveAsync(tx, ct);
        return row.Status();
    }

    public async Task<MailboxStatus?> DisconnectAsync(OperatorId owner, MailboxId mailbox, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var row = await LockAsync(owner, mailbox, ct);
        if (row is null) return null;
        row.State = MailboxState.Revoked;
        row.ProtectedCredentials = null;
        row.ProtectedCursor = null;
        row.ProtectedPendingCursor = null;
        row.CursorRevision = checked(row.CursorRevision + 1);
        row.UpdatedAt = clock.GetUtcNow();
        await SaveAsync(tx, ct);
        return row.Status();
    }

    public async Task<OutlookReadResult> ReadPageAsync(OperatorId owner, MailboxId mailbox, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var row = await LockAsync(owner, mailbox, ct);
        if (row is null) return new(MailReadStatus.ReauthorizationRequired);
        var token = await AccessAsync(row, ct);
        if (token is null)
        {
            await SaveAsync(tx, ct);
            return new(row.State == MailboxState.RefreshFailed ? MailReadStatus.RetryableFailure : MailReadStatus.ReauthorizationRequired);
        }

        MailCursor? previous = row.ProtectedCursor is null ? null : new(Unprotect<string>(row, row.Id, 5, row.ProtectedCursor));
        if (previous is { } cursor && !OutlookFixtureParser.ValidCursor(cursor)) return new(MailReadStatus.InvalidCursor);
        FixtureGraphResponse? response = null;
        for (int i = 0; i < 3; i++)
        {
            response = await ExchangeAsync(new(FixtureGraphOperation.ReadInboxDelta, token, Cursor: previous), ct);
            if (response?.StatusCode is not (429 or 503) || i == 2 ||
                response.RetryAfter is not { } wait || wait < TimeSpan.Zero || wait > TimeSpan.FromSeconds(30)) break;
            await Task.Delay(wait, clock, ct);
        }

        OutlookReadResult result;
        if (response?.StatusCode == 200)
        {
            var page = OutlookFixtureParser.ParsePage(response.Body, mailbox, row.CursorRevision, previous);
            result = page is null ? new(MailReadStatus.InvalidResult) : new(MailReadStatus.Success, page);
            if (page is not null)
                row.ProtectedPendingCursor = Protect(row, row.Id, 5, new PendingCheckpoint(page.NextCursor.Value, PageDigest(page)));
        }
        else
        {
            if (response?.StatusCode is 401 or 403) RequireReauthorization(row);
            result = new(response?.StatusCode switch
            {
                401 or 403 => MailReadStatus.ReauthorizationRequired,
                410 => MailReadStatus.InvalidCursor,
                null or 429 or >= 500 => MailReadStatus.RetryableFailure,
                _ => MailReadStatus.PermanentFailure,
            });
        }

        await SaveAsync(tx, ct);
        return result;
    }

    public async Task<bool> AcknowledgePageAsync(OperatorId owner, OutlookFixturePage page, CancellationToken ct)
    {
        if (page.Messages.Count != 0) return false; // Nonempty pages must use atomic response processing.
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var row = await LockAsync(owner, page.Mailbox, ct);
        if (row is null || !CommitPendingCursor(row, page)) return false;
        await SaveAsync(tx, ct);
        return true;
    }

    internal bool CommitPendingCursor(OutlookMailboxRow row, OutlookFixturePage page)
    {
        if (row.State != MailboxState.Ready || row.Id != page.Mailbox.Value || row.CursorRevision != page.CursorRevision ||
            row.ProtectedPendingCursor is null || !OutlookFixtureParser.ValidCursor(page.NextCursor) ||
            Unprotect<PendingCheckpoint>(row, row.Id, 5, row.ProtectedPendingCursor) !=
                new PendingCheckpoint(page.NextCursor.Value, PageDigest(page))) return false;

        row.ProtectedCursor = Protect(row, row.Id, 5, page.NextCursor.Value);
        row.ProtectedPendingCursor = null;
        row.CursorRevision = checked(row.CursorRevision + 1);
        row.UpdatedAt = clock.GetUtcNow();
        return true;
    }

    public async Task<MailSubmissionResult> SubmitFixtureAsync(OperatorId owner, MailboxId mailbox, FixtureMailRequest request,
        CancellationToken ct, bool dryRun = true)
    {
        if (dryRun) return new(MailSubmissionStatus.DryRunBlocked);
        // Persist an uncertainty guard before even a fictional provider invocation.
        await using (var tx = await context.Database.BeginTransactionAsync(ct))
        {
            var row = await LockAsync(owner, mailbox, ct);
            if (row is null) return new(MailSubmissionStatus.ReauthorizationRequired);
            var prior = await context.Set<OutlookSubmissionRow>().AsNoTracking().SingleOrDefaultAsync(item => item.ActionId == request.Action.Value, ct);
            if (prior is not null)
                return prior.MailboxId == mailbox.Value ? Result(row, prior) : new(MailSubmissionStatus.InvalidResult);
            if (!await ValidIntentAsync(owner, request, ct)) return new(MailSubmissionStatus.PermanentFailure);
            if (await AccessAsync(row, ct) is null)
            {
                await SaveAsync(tx, ct);
                return new(MailSubmissionStatus.ReauthorizationRequired);
            }
            context.Add(new OutlookSubmissionRow
            {
                ActionId = request.Action.Value,
                MailboxId = mailbox.Value,
                Status = MailSubmissionStatus.DeliveryUnknown,
                CreatedAt = clock.GetUtcNow()
            });
            await SaveAsync(tx, ct);
        }

        await using var submissionTx = await context.Database.BeginTransactionAsync(ct);
        var current = await LockAsync(owner, mailbox, ct);
        if (current is null) return new(MailSubmissionStatus.DeliveryUnknown);
        var submission = await context.Set<OutlookSubmissionRow>().SingleAsync(row => row.ActionId == request.Action.Value, ct);
        var access = await AccessAsync(current, ct);
        if (access is null || !await ValidIntentAsync(owner, request, ct))
        {
            submission.Status = MailSubmissionStatus.ReauthorizationRequired;
        }
        else
        {
            var response = await ExchangeAsync(new(FixtureGraphOperation.SubmitSynthetic, access, Mail: request, Action: request.Action), ct);
            submission.Status = response?.StatusCode switch
            {
                202 when string.IsNullOrWhiteSpace(response.Body) => MailSubmissionStatus.AcceptedAwaitingReceipt,
                401 or 403 => MailSubmissionStatus.ReauthorizationRequired,
                429 => MailSubmissionStatus.DefinitelyNotSentRetryable,
                400 => MailSubmissionStatus.PermanentFailure,
                _ => MailSubmissionStatus.DeliveryUnknown,
            };
            if (response?.StatusCode is 401 or 403) RequireReauthorization(current);
        }

        await SaveAsync(submissionTx, ct);
        return new(submission.Status);
    }

    public async Task<MailSubmissionResult> LookupFixtureAsync(OperatorId owner, MailboxId mailbox, ActionIntentId action, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var row = await LockAsync(owner, mailbox, ct);
        if (row is null) return new(MailSubmissionStatus.ReauthorizationRequired);
        var submission = await context.Set<OutlookSubmissionRow>().SingleOrDefaultAsync(item =>
            item.ActionId == action.Value && item.MailboxId == mailbox.Value, ct);
        if (submission is null) return new(MailSubmissionStatus.DeliveryUnknown);
        await context.Entry(submission).ReloadAsync(ct);
        if (submission.Status == MailSubmissionStatus.Accepted) return Result(row, submission);
        if (submission.Status is not (MailSubmissionStatus.DeliveryUnknown or MailSubmissionStatus.AcceptedAwaitingReceipt))
            return new(MailSubmissionStatus.DeliveryUnknown);
        var intent = await context.Set<ActionIntentRow>().AsNoTracking().SingleAsync(item => item.Id == action.Value, ct);
        var site = await new BrokerRegistryRepository(context).FindSiteAsync(new(intent.SiteId), ct);
        var request = FixtureMailRequest.Prepare(action, site!);
        if (!await ValidIntentAsync(owner, request, ct, allowUnknown: true)) return new(MailSubmissionStatus.ReauthorizationRequired);
        var token = await AccessAsync(row, ct);
        if (token is null)
        {
            await SaveAsync(tx, ct);
            return new(MailSubmissionStatus.ReauthorizationRequired);
        }
        var response = await ExchangeAsync(new(FixtureGraphOperation.LookupSentSynthetic, token, Action: action), ct);
        if (response?.StatusCode is 401 or 403) RequireReauthorization(row);
        var receipt = response?.StatusCode == 200 ? OutlookFixtureParser.ParseReceipt(response.Body, action, request.Recipient) : null;
        if (receipt is not null)
        {
            string key = OutlookFixtureKeys.Identity(row.Id, receipt.InternetMessageId, "receipt");
            if (await context.Set<OutlookSubmissionRow>().AnyAsync(item =>
                item.MailboxId == row.Id && item.ActionId != action.Value && item.ReceiptMessageKey == key, ct))
                receipt = null;
        }
        if (receipt is not null)
        {
            submission.Status = MailSubmissionStatus.Accepted;
            submission.ProtectedReceipt = Protect(row, action.Value, 6, receipt);
            submission.ReceiptMessageKey = OutlookFixtureKeys.Identity(row.Id, receipt.InternetMessageId, "receipt");
        }
        await SaveAsync(tx, ct);
        return receipt is null ? new(MailSubmissionStatus.DeliveryUnknown) : new(MailSubmissionStatus.Accepted, receipt.Receipt);
    }

    private async Task<bool> ValidIntentAsync(OperatorId owner, FixtureMailRequest request, CancellationToken ct, bool allowUnknown = false)
    {
        var intent = await context.Set<ActionIntentRow>().AsNoTracking().SingleOrDefaultAsync(row =>
            row.Id == request.Action.Value && row.OwnerId == owner.Value && row.Channel == BrokerChannelKind.OptOutEmail &&
            row.SyntheticFaultExercise && (row.State == IntentState.SyntheticInProgress || allowUnknown && row.State == IntentState.DeliveryUnknown), ct);
        if (intent is null) return false;
        var profile = await context.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles WHERE "OwnerId"={owner.Value} AND "Id"={intent.ProfileId} FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        if (profile?.Metadata().Allows(ProfileScope.Removal) != true) return false;
        var site = await new BrokerRegistryRepository(context).FindSiteAsync(new(intent.SiteId), ct);
        return site is not null && FixtureMailRequest.Prepare(request.Action, site).Recipient == request.Recipient;
    }

    private async Task<string?> AccessAsync(OutlookMailboxRow row, CancellationToken ct)
    {
        if (row.State is not (MailboxState.Ready or MailboxState.RefreshFailed) || row.ProtectedCredentials is null) return null;
        var cache = Unprotect<FixtureTokenCache>(row, row.Id, 4, row.ProtectedCredentials);
        if (!FixtureToken(cache.AccessToken) || !FixtureToken(cache.RefreshToken))
        {
            RequireReauthorization(row);
            return null;
        }
        if (row.State == MailboxState.Ready && cache.ExpiresAt > clock.GetUtcNow().AddMinutes(2)) return cache.AccessToken;
        FixtureOAuthResult result;
        try
        {
            result = await authority.AcquireSilentFixtureAsync(row.Configuration(), cache.RefreshToken, ct).WaitAsync(TimeSpan.FromSeconds(10), ct);
        }
        catch (Exception)
        {
            result = new(FixtureOAuthStatus.TemporarilyUnavailable);
        }
        ApplyTokenResult(row, result, interactive: false);
        return row.State == MailboxState.Ready ? result.Cache!.AccessToken : null;
    }

    private void ApplyTokenResult(OutlookMailboxRow row, FixtureOAuthResult? result, bool interactive)
    {
        if (result is { Status: FixtureOAuthStatus.Success, Cache: { } cache } &&
            result.VerifiedFixtureAccount == row.FixtureAccountId && result.GrantedMailScopes is { Count: 2 } scopes &&
            scopes.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(["Mail.Read", "Mail.Send"]) &&
            FixtureToken(cache.AccessToken) && FixtureToken(cache.RefreshToken) &&
            cache.ExpiresAt > clock.GetUtcNow() && cache.ExpiresAt <= clock.GetUtcNow().AddDays(1))
        {
            row.ProtectedCredentials = Protect(row, row.Id, 4, cache);
            row.State = MailboxState.Ready;
        }
        else if (!interactive && result?.Status == FixtureOAuthStatus.TemporarilyUnavailable && row.ProtectedCredentials is not null)
            row.State = MailboxState.RefreshFailed;
        else if (result?.Status == FixtureOAuthStatus.Revoked)
        {
            row.State = MailboxState.Revoked;
            row.ProtectedCredentials = null;
            row.ProtectedPendingCursor = null;
        }
        else RequireReauthorization(row);
        row.UpdatedAt = clock.GetUtcNow();
    }

    private static bool FixtureToken(string? token) => token is { Length: > 8 and <= 4096 } &&
        token.StartsWith("fixture-", StringComparison.Ordinal) && !token.Any(ch => char.IsControl(ch) || char.IsWhiteSpace(ch));

    private static void RequireReauthorization(OutlookMailboxRow row)
    {
        row.ProtectedCredentials = null;
        row.ProtectedPendingCursor = null;
        row.State = MailboxState.ReauthorizationRequired;
    }

    private async Task<FixtureGraphResponse?> ExchangeAsync(FixtureGraphRequest request, CancellationToken ct)
    {
        try
        {
            return await transport.ExchangeFixtureAsync(request, ct).WaitAsync(TimeSpan.FromSeconds(10), ct);
        }
        catch (Exception)
        {
            // Never log raw provider failures. After a potential write this is uncertain, not retry permission.
            return null;
        }
    }

    internal async Task<OutlookMailboxRow?> LockAsync(OperatorId owner, MailboxId mailbox, CancellationToken ct)
    {
        var row = await context.Set<OutlookMailboxRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.outlook_fixture_mailboxes WHERE "OwnerId"={owner.Value} AND "Id"={mailbox.Value} FOR UPDATE
            """).SingleOrDefaultAsync(ct);
        if (row is not null) await context.Entry(row).ReloadAsync(ct);
        return row;
    }

    internal OutlookSentFixtureReceipt UnprotectReceipt(OutlookMailboxRow mailbox, OutlookSubmissionRow submission) =>
        Unprotect<OutlookSentFixtureReceipt>(mailbox, submission.ActionId, 6, submission.ProtectedReceipt!);

    private MailSubmissionResult Result(OutlookMailboxRow row, OutlookSubmissionRow submission) =>
        new(submission.Status, submission.ProtectedReceipt is null ? null : UnprotectReceipt(row, submission).Receipt);

    private byte[] Protect<T>(OutlookMailboxRow row, Guid objectId, byte purpose, T value)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(value);
        try { return protector.ProtectMailbox(new(row.OwnerId), row.Id, objectId, purpose, data); }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    private T Unprotect<T>(OutlookMailboxRow row, Guid objectId, byte purpose, byte[] value)
    {
        byte[] data = protector.UnprotectMailbox(new(row.OwnerId), row.Id, objectId, purpose, value);
        try { return JsonSerializer.Deserialize<T>(data) ?? throw new ProtectedStorageException("Invalid protected mailbox state."); }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    // Bind acknowledgement to the exact fully validated page, not only a caller-supplied URL.
    private sealed record PendingCheckpoint(string Cursor, string Digest);
    private static string PageDigest(OutlookFixturePage page)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(page);
        try { return Convert.ToHexString(SHA256.HashData(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private async Task SaveAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx, CancellationToken ct)
    {
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
