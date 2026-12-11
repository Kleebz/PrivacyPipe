using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Tests;

[TestClass]
public sealed class OutboundPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly PolicyLimits Limits = new();
    private static readonly PolicyRequest Reminder = new(new OperatorId(Guid.NewGuid()), new ProfileId(Guid.NewGuid()),
        new AttemptId(Guid.NewGuid()), new BrokerSiteId("policy-fixture"), BrokerChannelKind.OptOutForm, ContactPurpose.Reminder, false);

    private static PolicyFacts Facts(int wait = 14, int reminders = 2)
    {
        var source = new RegistryProvenance(RegistrySourceKind.FictionalFixture, new Uri("https://policy.fixture.invalid"), Now.AddDays(-1));
        var site = new BrokerSite(Reminder.Site, new("policy-fixture"), source.Source, source,
            BrokerCapability.RemovalRequest | BrokerCapability.DirectInquiry, "fixture", "1.0",
            new BrokerPolicyMetadata(source.Source, wait, reminders, true),
            [new(BrokerChannelKind.OptOutForm, new Uri("https://policy.fixture.invalid/optout"), true, source),
             new(BrokerChannelKind.PrivacyInquiry, new Uri("https://policy.fixture.invalid/inquiry"), true, source)]);
        return new(true, site, true, AttemptStatus.AwaitingResponse, true, false, false, new(),
            Now.AddDays(-14), 1, 0, 0, 0);
    }

    [TestMethod]
    public void ReminderBoundariesRespectLongerWaitAndAcknowledgedDeadlines()
    {
        var facts = Facts();
        Assert.AreEqual(PolicyReason.TooSoon, OutboundPolicy.Evaluate(Reminder, facts, Limits, Now.AddTicks(-1)));
        Assert.AreEqual(PolicyReason.DryRunEligible, OutboundPolicy.Evaluate(Reminder, facts, Limits, Now));
        Assert.AreEqual(PolicyReason.TooSoon, OutboundPolicy.Evaluate(Reminder, Facts(wait: 21), Limits, Now));
        Assert.AreEqual(PolicyReason.DryRunEligible, OutboundPolicy.Evaluate(Reminder, Facts(wait: 21), Limits, Now.AddDays(7)));
        Assert.AreEqual(PolicyReason.TooSoon, OutboundPolicy.Evaluate(Reminder, Facts(wait: 0), Limits, Now.AddDays(-1)));
        Assert.AreEqual(PolicyReason.ReminderLimit, OutboundPolicy.Evaluate(Reminder, Facts(reminders: 0), Limits, Now));
        Assert.AreEqual(PolicyReason.ReminderLimit, OutboundPolicy.Evaluate(Reminder, Facts(reminders: 5) with { Reminders = 2 }, Limits, Now));
        Assert.AreEqual(PolicyReason.DeadlinePending, OutboundPolicy.Evaluate(Reminder,
            facts with { Controls = new(AcknowledgedDeadline: Now.AddDays(1)) }, Limits, Now));
        Assert.AreEqual(PolicyReason.DryRunEligible, OutboundPolicy.Evaluate(Reminder,
            facts with { Controls = new(AcknowledgedDeadline: Now) }, Limits, Now));
    }

    [TestMethod]
    public void RejectsStaleForbiddenUnapprovedPausedStoppedAndLive()
    {
        var facts = Facts();
        Assert.AreEqual(PolicyReason.LiveDisabled, OutboundPolicy.Evaluate(Reminder with { DryRun = false }, facts, Limits, Now));
        Assert.AreEqual(PolicyReason.ForbiddenChannel, OutboundPolicy.Evaluate(Reminder with { Channel = BrokerChannelKind.Unknown }, facts, Limits, Now));
        Assert.AreEqual(PolicyReason.Unauthorized, OutboundPolicy.Evaluate(Reminder, facts with { Authorized = false }, Limits, Now));
        Assert.AreEqual(PolicyReason.NoFreshBasis, OutboundPolicy.Evaluate(Reminder, facts with { FreshMatch = false }, Limits, Now));
        Assert.AreEqual(PolicyReason.Paused, OutboundPolicy.Evaluate(Reminder, facts with { GloballyPaused = true }, Limits, Now));
        Assert.AreEqual(PolicyReason.Paused, OutboundPolicy.Evaluate(Reminder, facts with { OrganizationPaused = true }, Limits, Now));
        Assert.AreEqual(PolicyReason.Stopped, OutboundPolicy.Evaluate(Reminder, facts with { Controls = new(Stopped: true) }, Limits, Now));
        Assert.AreEqual(PolicyReason.DisclosureNotApproved, OutboundPolicy.Evaluate(Reminder with { SensitiveDisclosure = true }, facts, Limits, Now));
        Assert.AreEqual(PolicyReason.GlobalLimit, OutboundPolicy.Evaluate(Reminder, facts with { GlobalContactsToday = 10 }, Limits, Now));
        Assert.AreEqual(PolicyReason.OrganizationLimit, OutboundPolicy.Evaluate(Reminder, facts with { OrganizationContactsToday = 1 }, Limits, Now));

        var inquiry = Reminder with { Purpose = ContactPurpose.DirectInquiry, Channel = BrokerChannelKind.PrivacyInquiry };
        var noMatch = facts with { FreshMatch = false, Status = AttemptStatus.Created, InitialContacts = 0, LastContact = null };
        Assert.AreEqual(PolicyReason.NoFreshBasis, OutboundPolicy.Evaluate(inquiry, noMatch, Limits, Now));
        Assert.AreEqual(PolicyReason.DryRunEligible, OutboundPolicy.Evaluate(inquiry, noMatch with { Controls = new(InquiryApproved: true) }, Limits, Now));
    }
}
