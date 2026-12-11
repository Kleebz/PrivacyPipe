using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Mail;
using PrivacyPipe.Application.Outbox;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Infrastructure.Mail;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
public sealed class FixtureMailboxTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task FullSyntheticSendReadCycleDeduplicatesAndDryRunDoesNotCallProvider()
    {
        var ct = TestContext.CancellationToken;
        var fake = new FixtureMailbox(new WorkflowFixture.Clock(Now));
        var port = new FixtureEmailPort(fake);
        var request = FixtureMailRequest.Prepare(new(Guid.NewGuid()), Site());
        Assert.AreEqual("fixture-contact@broker.invalid", request.Recipient);
        StringAssert.Contains(request.PlainText, request.Correlation.Value.ToString("N"));
        StringAssert.Contains(request.PlainText, "No personal data or attachments");
        Assert.DoesNotContain(request.Recipient, request.ToString());
        Assert.AreEqual(MailSubmissionStatus.DryRunBlocked, (await port.SubmitAsync(request, ct)).Status);
        Assert.AreEqual(0, fake.SubmissionCount);

        var submitted = await Task.WhenAll(port.SubmitAsync(request, ct, dryRun: false), port.SubmitAsync(request, ct, dryRun: false));
        Assert.AreEqual(MailSubmissionStatus.Accepted, submitted[0].Status);
        Assert.AreEqual(submitted[0], submitted[1]);
        Assert.AreEqual(1, fake.SubmissionCount);
        var receipt = submitted[0].Receipt!;
        Assert.AreEqual(request.Action, receipt.Action);
        Assert.AreEqual(request.Correlation, receipt.Correlation);
        Assert.AreEqual(submitted[0], await port.LookupAsync(request.Action, ct));

        var reply = fake.AddNoRecordFixture(request.Action);
        fake.ReplayFixture(reply.Message);
        using var reader = new FixtureMailboxReader(fake);
        var first = await reader.ReadAsync(1, ct);
        Assert.AreEqual(MailReadStatus.Success, first.Status);
        Assert.IsTrue(first.HasMore);
        Assert.AreEqual(receipt.Thread, first.Messages!.Single().Thread);
        Assert.AreEqual(receipt.Message, first.Messages!.Single().ReplyTo);
        Assert.AreEqual(receipt.Correlation, first.Messages!.Single().Correlation);
        var cursor = first.NextCursor;
        var duplicate = await reader.ReadAsync(1, ct);
        Assert.AreEqual(MailReadStatus.Success, duplicate.Status);
        Assert.IsEmpty(duplicate.Messages!);
        Assert.AreNotEqual(cursor, duplicate.NextCursor);
        Assert.IsFalse(duplicate.HasMore);
        Assert.IsEmpty((await reader.ReadAsync(1, ct)).Messages!);

        var conflict = FixtureMailRequest.Prepare(request.Action, Site(recipient: "different@broker.invalid"));
        Assert.AreEqual(MailSubmissionStatus.InvalidResult, (await port.SubmitAsync(conflict, ct, dryRun: false)).Status);
        Assert.AreEqual(1, fake.SubmissionCount);
    }

    [TestMethod]
    public async Task UnknownDeliveryIsNotRetriedAndLookupRequiresPositiveReceipt()
    {
        var ct = TestContext.CancellationToken;
        var request = FixtureMailRequest.Prepare(new(Guid.NewGuid()), Site());
        var fake = new FixtureMailbox(new WorkflowFixture.Clock(Now), FixtureSubmissionBehavior.AcceptedButUnknown);
        var port = new FixtureEmailPort(fake);
        var result = await port.SubmitAsync(request, ct, dryRun: false);
        Assert.AreEqual(MailSubmissionStatus.DeliveryUnknown, result.Status);
        Assert.IsNull(result.Receipt);
        Assert.AreEqual(1, fake.SubmissionCount);
        Assert.AreEqual(result, await port.SubmitAsync(request, ct, dryRun: false));
        Assert.AreEqual(1, fake.SubmissionCount);
        var reconciled = await port.LookupAsync(request.Action, ct);
        Assert.AreEqual(MailSubmissionStatus.Accepted, reconciled.Status);
        Assert.AreEqual(request.Correlation, reconciled.Receipt!.Correlation);

        var unknownFake = new FixtureMailbox(new WorkflowFixture.Clock(Now), FixtureSubmissionBehavior.UnknownWithoutReceipt);
        var unknown = new FixtureEmailPort(unknownFake);
        Assert.AreEqual(MailSubmissionStatus.DeliveryUnknown, (await unknown.SubmitAsync(request, ct, false)).Status);
        Assert.AreEqual(MailSubmissionStatus.DeliveryUnknown, (await unknown.LookupAsync(request.Action, ct)).Status);
        Assert.AreEqual(1, unknownFake.SubmissionCount);

        var definite = new FixtureEmailPort(new FixtureMailbox(new WorkflowFixture.Clock(Now), FixtureSubmissionBehavior.DefinitelyNotSent));
        Assert.AreEqual(MailSubmissionStatus.DefinitelyNotSentRetryable, (await definite.SubmitAsync(request, ct, false)).Status);
        Assert.AreEqual(MailSubmissionStatus.DeliveryUnknown, (await definite.LookupAsync(request.Action, ct)).Status);
    }

    [TestMethod]
    public async Task MalformedProviderResultsFailClosedWithoutAdvancingReadCursor()
    {
        var ct = TestContext.CancellationToken;
        var request = FixtureMailRequest.Prepare(new(Guid.NewGuid()), Site());
        var provider = new MalformedProvider();
        var port = new FixtureEmailPort(provider);
        Assert.AreEqual(MailSubmissionStatus.DryRunBlocked, (await port.SubmitAsync(request, ct)).Status);
        Assert.AreEqual(0, provider.Calls);
        Assert.AreEqual(MailSubmissionStatus.InvalidResult, (await port.SubmitAsync(request, ct, false)).Status);
        provider.SendResult = new(MailSubmissionStatus.Accepted, new(new(Guid.NewGuid()), request.Correlation,
            new("synthetic-message"), new("synthetic-thread")));
        Assert.AreEqual(MailSubmissionStatus.InvalidResult, (await port.SubmitAsync(request, ct, false)).Status);
        provider.Throw = true;
        Assert.AreEqual(MailSubmissionStatus.DeliveryUnknown, (await port.SubmitAsync(request, ct, false)).Status);
        provider.Throw = false;

        using var reader = new FixtureMailboxReader(provider);
        provider.ReadResult = new(MailReadStatus.Success, [], null);
        Assert.AreEqual(MailReadStatus.InvalidResult, (await reader.ReadAsync(2, ct)).Status);
        Assert.IsNull(reader.Cursor);
        var item = new MailReadItem(new("fixture-id"), new("fixture-thread"), new("fixture-reply-to"),
            request.Correlation, Now, "Synthetic response.");
        provider.ReadResult = new(MailReadStatus.Success, [item, item with { PlainText = "Synthetic conflicting response." }], new("next"));
        Assert.AreEqual(MailReadStatus.InvalidResult, (await reader.ReadAsync(2, ct)).Status);
        Assert.IsNull(reader.Cursor);

        provider.ReadResult = new(MailReadStatus.Success, [item], new("next"));
        Assert.AreEqual(item, (await reader.ReadAsync(2, ct)).Messages!.Single());
        Assert.AreEqual(new MailCursor("next"), reader.Cursor);
        provider.ReadResult = new(MailReadStatus.Success, [item with { PlainText = "Synthetic conflict after commit." }], new("later"));
        Assert.AreEqual(MailReadStatus.InvalidResult, (await reader.ReadAsync(2, ct)).Status);
        Assert.AreEqual(new MailCursor("next"), reader.Cursor);
        provider.ReadResult = new(MailReadStatus.Success, [item], new("later"));
        Assert.IsEmpty((await reader.ReadAsync(2, ct)).Messages!);
        Assert.AreEqual(new MailCursor("later"), reader.Cursor);
    }

    [TestMethod]
    public void OnlyExplicitlyReviewedFictionalEmailChannelCanPrepareTemplate()
    {
        var action = new ActionIntentId(Guid.NewGuid());
        Assert.ThrowsExactly<ArgumentException>(() => FixtureMailRequest.Prepare(action, Site(enabled: false)));
        Assert.ThrowsExactly<ArgumentException>(() => FixtureMailRequest.Prepare(action, Site(official: true)));
        Assert.ThrowsExactly<ArgumentException>(() => FixtureMailRequest.Prepare(action, Site(ambiguous: true)));
        Assert.ThrowsExactly<ArgumentException>(() => FixtureMailRequest.Prepare(new(Guid.Empty), Site()));
    }

    public TestContext TestContext { get; set; } = null!;

    private static BrokerSite Site(bool enabled = true, bool official = false, bool ambiguous = false,
        string recipient = "fixture-contact@broker.invalid")
    {
        var source = new RegistryProvenance(official ? RegistrySourceKind.OfficialPublication : RegistrySourceKind.FictionalFixture,
            new Uri("https://registry.fixture.invalid/mail"), Now.AddDays(-1));
        List<BrokerChannel> channels = [new(BrokerChannelKind.OptOutEmail, new Uri("mailto:" + recipient), enabled, source)];
        if (ambiguous) channels.Add(new(BrokerChannelKind.OptOutEmail, new Uri("mailto:other@broker.invalid"), true, source));
        return new(new("mail-fixture-site"), new("mail-fixture-org"), new Uri("https://broker.invalid"), source,
            BrokerCapability.RemovalRequest, "fixture", "1.0", new BrokerPolicyMetadata(source.Source, 14, 2, true), channels);
    }

    private sealed class MalformedProvider : IFixtureEmailProvider
    {
        public int Calls { get; private set; }
        public bool Throw { get; set; }
        public MailSubmissionResult SendResult { get; set; } = new(MailSubmissionStatus.Accepted);
        public MailReadResult ReadResult { get; set; } = new(MailReadStatus.Success);

        public Task<MailSubmissionResult> SubmitFixtureAsync(FixtureMailRequest request, CancellationToken ct)
        {
            Calls++;
            if (Throw) throw new TimeoutException("Synthetic timeout");
            return Task.FromResult(SendResult);
        }

        public Task<MailSubmissionResult> LookupFixtureAsync(ActionIntentId action, CancellationToken ct) => Task.FromResult(SendResult);
        public Task<MailReadResult> ReadFixturesAsync(MailCursor? cursor, int maximum, CancellationToken ct) => Task.FromResult(ReadResult);
    }
}
