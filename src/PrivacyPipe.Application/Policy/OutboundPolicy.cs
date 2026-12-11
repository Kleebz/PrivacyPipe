using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Policy;

public enum ContactPurpose { InitialRemoval = 1, DirectInquiry, Reminder }
public enum PolicyReason
{
    DryRunEligible = 1, LiveDisabled, Unauthorized, ForbiddenChannel, Paused, Stopped,
    InvalidState, NoFreshBasis, DisclosureNotApproved, TooSoon, DeadlinePending,
    ReminderLimit, OrganizationLimit, GlobalLimit, DuplicateInitial,
}

public sealed record PolicyRequest(OperatorId Owner, ProfileId Profile, AttemptId Attempt, BrokerSiteId Site,
    BrokerChannelKind Channel, ContactPurpose Purpose, bool SensitiveDisclosure, bool DryRun = true);

public sealed record PolicyDecision(Guid Id, PolicyReason Reason, DateTimeOffset EvaluatedAt)
{
    // Deliberately never a permission to send.
    public bool EligibleForSimulation => Reason == PolicyReason.DryRunEligible;
}

public sealed record PolicyLimits
{
    public PolicyLimits(int organizationDaily = 1, int globalDaily = 10)
    {
        if (organizationDaily is < 1 or > 100 || globalDaily is < 1 or > 1000)
        {
            throw new ArgumentException("Invalid simulation contact limits.");
        }

        OrganizationDaily = organizationDaily;
        GlobalDaily = globalDaily;
    }

    public int OrganizationDaily { get; }
    public int GlobalDaily { get; }
}

public sealed record AttemptContactControls(bool Paused = false, bool Stopped = false,
    bool InquiryApproved = false, bool DisclosureApproved = false, DateTimeOffset? AcknowledgedDeadline = null);

public sealed record PolicyFacts(bool Authorized, BrokerSite? Site, bool OrganizationMatches,
    AttemptStatus? Status, bool FreshMatch, bool GloballyPaused, bool OrganizationPaused,
    AttemptContactControls Controls, DateTimeOffset? LastContact, int InitialContacts, int Reminders,
    int OrganizationContactsToday, int GlobalContactsToday);

/// <summary>Pure dry-run policy. It never grants permission for external delivery.</summary>
public static class OutboundPolicy
{
    public const int ProposedWaitDays = 14;
    public const int ProposedMaxReminders = 2;

    public static PolicyReason Evaluate(PolicyRequest request, PolicyFacts facts, PolicyLimits limits, DateTimeOffset now)
    {
        if (!request.DryRun) return PolicyReason.LiveDisabled;
        if (!facts.Authorized) return PolicyReason.Unauthorized;
        if (facts.Site is not { } site || !facts.OrganizationMatches ||
            site.RelationshipEvidence.Kind != RegistrySourceKind.FictionalFixture || !site.Policy.Reviewed ||
            !Enum.IsDefined(request.Purpose) ||
            site.Channels.Count(channel => channel.Kind == request.Channel && channel.Enabled &&
                channel.Evidence?.Kind == RegistrySourceKind.FictionalFixture) != 1 ||
            (request.Purpose == ContactPurpose.DirectInquiry
                ? request.Channel != BrokerChannelKind.PrivacyInquiry
                : request.Purpose == ContactPurpose.InitialRemoval
                    ? request.Channel is not (BrokerChannelKind.OptOutEmail or BrokerChannelKind.OptOutForm)
                    : request.Channel is not (BrokerChannelKind.OptOutEmail or BrokerChannelKind.OptOutForm or BrokerChannelKind.PrivacyInquiry)))
        {
            return PolicyReason.ForbiddenChannel;
        }

        if (facts.Controls.Stopped) return PolicyReason.Stopped;
        if (facts.GloballyPaused || facts.OrganizationPaused || facts.Controls.Paused) return PolicyReason.Paused;
        bool reminder = request.Purpose == ContactPurpose.Reminder;
        if (reminder ? facts.Status is not (AttemptStatus.AwaitingResponse or AttemptStatus.FollowUpDue)
            : facts.Status is not (AttemptStatus.Created or AttemptStatus.PolicyChecked or AttemptStatus.Prepared))
        {
            return PolicyReason.InvalidState;
        }

        if (request.Purpose == ContactPurpose.DirectInquiry || reminder && request.Channel == BrokerChannelKind.PrivacyInquiry)
        {
            if (!facts.Controls.InquiryApproved) return PolicyReason.NoFreshBasis;
        }
        else if (!facts.FreshMatch) return PolicyReason.NoFreshBasis;

        if (request.SensitiveDisclosure && !facts.Controls.DisclosureApproved) return PolicyReason.DisclosureNotApproved;
        if (!reminder && facts.InitialContacts != 0) return PolicyReason.DuplicateInitial;
        if (reminder)
        {
            if (facts.InitialContacts == 0 || facts.LastContact is null) return PolicyReason.InvalidState;
            if (facts.Reminders >= Math.Min(ProposedMaxReminders, site.Policy.MaximumFollowUps)) return PolicyReason.ReminderLimit;
            if (now < facts.Controls.AcknowledgedDeadline) return PolicyReason.DeadlinePending;
            if (now - facts.LastContact < TimeSpan.FromDays(Math.Max(ProposedWaitDays, site.Policy.MinimumWaitDays)))
                return PolicyReason.TooSoon;
        }

        if (facts.OrganizationContactsToday >= limits.OrganizationDaily) return PolicyReason.OrganizationLimit;
        if (facts.GlobalContactsToday >= limits.GlobalDaily) return PolicyReason.GlobalLimit;
        return PolicyReason.DryRunEligible;
    }
}
