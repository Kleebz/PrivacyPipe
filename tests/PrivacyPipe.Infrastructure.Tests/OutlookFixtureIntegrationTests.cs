using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Mail;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Mail.Outlook;
using PrivacyPipe.Infrastructure.Outbox;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
[DoNotParallelize]
public sealed class OutlookFixtureIntegrationTests
{
    [TestMethod]
    public async Task CredentialsAreProtectedRotatedAndRevocationPausesAllWork()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        List<string> capturedLogs = [];
        await using var context = await TestDatabase.OpenVerifiedAsync(ct, capturedLogs.Add);
        await using var other = await TestDatabase.OpenVerifiedAsync(ct, capturedLogs.Add);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = new WorkflowFixture.Clock(new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero));
        var mock = new OutlookFixtureTestTransport(clock);
        var provider = new OutlookFixtureProvider(context, protector, mock, mock, clock);
        var owner = new OperatorId(Guid.NewGuid());
        var configuration = new OutlookDelegatedConfiguration(Guid.NewGuid(), Guid.NewGuid(), OutlookAccountKind.Personal);
        var mailbox = await provider.RegisterAsync(owner, configuration, true, ct);
        Assert.AreEqual(MailboxState.MissingCredentials, (await provider.StatusAsync(owner, mailbox, ct))!.State);
        Assert.AreEqual(MailReadStatus.ReauthorizationRequired, (await provider.ReadPageAsync(owner, mailbox, ct)).Status);
        Assert.AreEqual(0, mock.TransportCalls);
        Assert.IsNull(await provider.AuthorizeFixtureAsync(new OperatorId(Guid.NewGuid()), mailbox, true, ct));
        Assert.AreEqual(0, mock.InteractiveCalls);
        mock.WrongAccount = true;
        Assert.AreEqual(MailboxState.ReauthorizationRequired, (await provider.AuthorizeFixtureAsync(owner, mailbox, true, ct))!.State);
        mock.WrongAccount = false;
        Assert.AreEqual(MailboxState.Ready, (await provider.AuthorizeFixtureAsync(owner, mailbox, true, ct))!.State);

        var ciphertext = await context.Database.SqlQuery<byte[]>($"""
            SELECT "ProtectedCredentials" AS "Value" FROM privacypipe.outlook_fixture_mailboxes WHERE "Id" = {mailbox.Value}
            """).SingleAsync(ct);
        Assert.IsTrue(ciphertext.AsSpan().StartsWith("PP01"u8));
        Assert.DoesNotContain("fixture-access-", Encoding.UTF8.GetString(ciphertext));
        Assert.DoesNotContain("fixture-refresh-", Encoding.UTF8.GetString(ciphertext));

        string next = OutlookFixtureTestTransport.Cursor("first");
        mock.Responses.Enqueue(new(200, OutlookFixtureTestTransport.Page(next)));
        var page = (await provider.ReadPageAsync(owner, mailbox, ct)).Page!;
        Assert.AreEqual(0, (await provider.StatusAsync(owner, mailbox, ct))!.CursorRevision);
        var forged = new OutlookFixturePage(mailbox, page.CursorRevision, new(OutlookFixtureTestTransport.Cursor("forged")), false, []);
        Assert.IsFalse(await provider.AcknowledgePageAsync(owner, forged, ct));
        Assert.IsTrue(await provider.AcknowledgePageAsync(owner, page, ct));
        Assert.IsFalse(await provider.AcknowledgePageAsync(owner, page, ct));
        Assert.AreEqual(1, (await provider.StatusAsync(owner, mailbox, ct))!.CursorRevision);

        // Fresh context uses the protected cursor and rotates credentials when expired.
        var reopened = new OutlookFixtureProvider(other, protector, mock, mock, clock);
        clock.Now = clock.Now.AddHours(2);
        mock.RefreshStatus = FixtureOAuthStatus.TemporarilyUnavailable;
        int priorCalls = mock.TransportCalls;
        Assert.AreEqual(MailReadStatus.RetryableFailure, (await reopened.ReadPageAsync(owner, mailbox, ct)).Status);
        Assert.AreEqual(MailboxState.RefreshFailed, (await reopened.StatusAsync(owner, mailbox, ct))!.State);
        Assert.AreEqual(priorCalls, mock.TransportCalls);
        mock.RefreshStatus = FixtureOAuthStatus.Success;
        mock.Responses.Enqueue(new(429, RetryAfter: TimeSpan.Zero));
        mock.Responses.Enqueue(new(200, OutlookFixtureTestTransport.Page("https://untrusted.fixture.invalid/path")));
        Assert.AreEqual(MailReadStatus.InvalidResult, (await reopened.ReadPageAsync(owner, mailbox, ct)).Status);
        Assert.AreEqual(2, mock.RefreshCalls);
        Assert.AreEqual("fixture-access-2", mock.LastAccess);
        Assert.AreEqual(new MailCursor(next), mock.LastCursor);
        Assert.AreEqual(1, (await reopened.StatusAsync(owner, mailbox, ct))!.CursorRevision);

        clock.Now = clock.Now.AddHours(2);
        mock.RefreshStatus = FixtureOAuthStatus.InvalidGrant;
        Assert.AreEqual(MailReadStatus.ReauthorizationRequired, (await reopened.ReadPageAsync(owner, mailbox, ct)).Status);
        Assert.AreEqual(MailboxState.ReauthorizationRequired, (await reopened.StatusAsync(owner, mailbox, ct))!.State);
        Assert.AreEqual(MailboxState.Revoked, (await provider.DisconnectAsync(owner, mailbox, ct))!.State);
        Assert.AreEqual(MailReadStatus.ReauthorizationRequired, (await reopened.ReadPageAsync(owner, mailbox, ct)).Status);
        Assert.AreEqual(0, await other.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM privacypipe.outlook_fixture_mailboxes WHERE "Id"={mailbox.Value}
              AND ("ProtectedCredentials" IS NOT NULL OR "ProtectedCursor" IS NOT NULL OR "ProtectedPendingCursor" IS NOT NULL)
            """).SingleAsync(ct));
        Assert.IsTrue(capturedLogs.Count > 0);
        Assert.IsFalse(capturedLogs.Any(line => line.Contains("fixture-access-", StringComparison.Ordinal) ||
            line.Contains("fixture-refresh-", StringComparison.Ordinal)));
        Assert.DoesNotContain("fixture-access-", new FixtureTokenCache("fixture-access-example", "fixture-refresh-example", clock.Now).ToString());
    }

    [TestMethod]
    public async Task MockSubmissionNeedsOutboxReservationAndNeverRepeatsUnknownOrAccepted()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = new WorkflowFixture.Clock(new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero));
        var mock = new OutlookFixtureTestTransport(clock);
        var provider = new OutlookFixtureProvider(context, protector, mock, mock, clock);
        var policy = await WorkflowFixture.CreateAsync(context, clock, "outlook-submit", ct, emailChannel: true);
        var mailbox = await provider.RegisterAsync(policy.Owner, new(Guid.NewGuid(), Guid.NewGuid(), OutlookAccountKind.Organization), true, ct);
        await provider.AuthorizeFixtureAsync(policy.Owner, mailbox, true, ct);
        var payload = (await new ProtectedEvidenceStore(context, protector, clock)
            .AddAsync(policy.Owner, policy.Profile, EvidenceCategory.Correspondence, "synthetic-payload", ct))!.Value;
        var outbox = new LocalOutbox(context, clock, new());
        var action = (await outbox.EnqueueAsync(new(policy, 0, payload, true), ct)).Id!.Value;
        var site = (await new BrokerRegistryRepository(context).FindSiteAsync(policy.Site, ct))!;
        var request = FixtureMailRequest.Prepare(action, site);
        Assert.AreEqual(MailSubmissionStatus.DryRunBlocked, (await provider.SubmitFixtureAsync(policy.Owner, mailbox, request, ct)).Status);
        Assert.AreEqual(MailSubmissionStatus.PermanentFailure, (await provider.SubmitFixtureAsync(policy.Owner, mailbox, request, ct, false)).Status);
        Assert.AreEqual(0, mock.TransportCalls);
        await outbox.ReserveAsync(policy.Owner, policy.Profile, action, ct);
        await outbox.RecordSyntheticStartAsync(policy.Owner, policy.Profile, action, ct);
        mock.Responses.Enqueue(new(202));
        Assert.AreEqual(MailSubmissionStatus.AcceptedAwaitingReceipt, (await provider.SubmitFixtureAsync(policy.Owner, mailbox, request, ct, false)).Status);
        Assert.AreEqual(MailSubmissionStatus.AcceptedAwaitingReceipt, (await provider.SubmitFixtureAsync(policy.Owner, mailbox, request, ct, false)).Status);
        Assert.AreEqual(1, mock.TransportCalls);
        mock.Responses.Enqueue(new(200, """{"value":[]}"""));
        Assert.AreEqual(MailSubmissionStatus.DeliveryUnknown, (await provider.LookupFixtureAsync(policy.Owner, mailbox, action, ct)).Status);
        mock.Responses.Enqueue(new(200, OutlookFixtureTestTransport.Receipt(action, request.Recipient)));
        var accepted = await provider.LookupFixtureAsync(policy.Owner, mailbox, action, ct);
        Assert.AreEqual(MailSubmissionStatus.Accepted, accepted.Status);
        Assert.AreEqual(action, accepted.Receipt!.Action);
        Assert.AreEqual(1, mock.Operations.Count(op => op == FixtureGraphOperation.SubmitSynthetic));

        var other = await WorkflowFixture.CreateAsync(context, clock, "outlook-unknown", ct, emailChannel: true);
        var otherMailbox = await provider.RegisterAsync(other.Owner, new(Guid.NewGuid(), Guid.NewGuid(), OutlookAccountKind.Personal), true, ct);
        await provider.AuthorizeFixtureAsync(other.Owner, otherMailbox, true, ct);
        var otherPayload = (await new ProtectedEvidenceStore(context, protector, clock)
            .AddAsync(other.Owner, other.Profile, EvidenceCategory.Correspondence, "synthetic-payload", ct))!.Value;
        var otherAction = (await outbox.EnqueueAsync(new(other, 0, otherPayload, true), ct)).Id!.Value;
        await outbox.ReserveAsync(other.Owner, other.Profile, otherAction, ct);
        await outbox.RecordSyntheticStartAsync(other.Owner, other.Profile, otherAction, ct);
        var otherSite = (await new BrokerRegistryRepository(context).FindSiteAsync(other.Site, ct))!;
        var otherRequest = FixtureMailRequest.Prepare(otherAction, otherSite);
        mock.Responses.Enqueue(new(503, RetryAfter: TimeSpan.Zero));
        Assert.AreEqual(MailSubmissionStatus.DeliveryUnknown, (await provider.SubmitFixtureAsync(other.Owner, otherMailbox, otherRequest, ct, false)).Status);
        await using var fresh = await TestDatabase.OpenVerifiedAsync(ct);
        var reopened = new OutlookFixtureProvider(fresh, protector, mock, mock, clock);
        Assert.AreEqual(MailSubmissionStatus.DeliveryUnknown, (await reopened.SubmitFixtureAsync(other.Owner, otherMailbox, otherRequest, ct, false)).Status);
        Assert.AreEqual(2, mock.Operations.Count(op => op == FixtureGraphOperation.SubmitSynthetic));
    }
}
