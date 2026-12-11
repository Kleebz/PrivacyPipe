using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Infrastructure.Agents;
using PrivacyPipe.Infrastructure.Audit;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Browser;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Mail.Outlook;
using PrivacyPipe.Infrastructure.Monitoring;
using PrivacyPipe.Infrastructure.Notifications;
using PrivacyPipe.Infrastructure.Outbox;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Retention;
using PrivacyPipe.Infrastructure.Review;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Persistence;

public sealed class PrivacyPipeDbContext(DbContextOptions<PrivacyPipeDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("privacypipe");
        var deletionMarker = modelBuilder.Entity<DeletionMarkerRow>();
        deletionMarker.ToTable("deletion_markers", table =>
            table.HasCheckConstraint("ck_deletion_marker", """ "Kind" IN (1, 2) AND length("Key") = 64 """));
        deletionMarker.HasKey(row => row.Key);
        deletionMarker.Property(row => row.Key).HasMaxLength(64);

        var profile = modelBuilder.Entity<ProfileRow>();
        profile.ToTable("profiles", table =>
        {
            table.HasCheckConstraint("ck_profiles_scope", """ "Scope" > 0 AND ("Scope" & 7) = "Scope" """);
            table.HasCheckConstraint("ck_profiles_kind", """ "Kind" IN (1, 2) """);
            table.HasCheckConstraint("ck_profiles_ids", """ "Id" <> '00000000-0000-0000-0000-000000000000' AND "OwnerId" <> '00000000-0000-0000-0000-000000000000' AND "Version" <> '00000000-0000-0000-0000-000000000000' """);
            table.HasCheckConstraint("ck_profiles_payload", """ octet_length("ProtectedPayload") > 0 """);
            table.HasCheckConstraint("ck_profiles_dates", """ "UpdatedAt" >= "AuthorizedAt" AND ("RevokedAt" IS NULL OR ("RevokedAt" >= "AuthorizedAt" AND "RevokedAt" <= "UpdatedAt")) """);
        });
        profile.HasKey(row => row.Id);
        profile.Property(row => row.Id).ValueGeneratedNever();
        profile.HasAlternateKey(row => new { row.OwnerId, row.Id });
        profile.Property(row => row.Version).IsConcurrencyToken();
        profile.Property(row => row.ProtectedPayload).IsRequired();

        var evidence = modelBuilder.Entity<EvidenceRow>();
        evidence.ToTable("evidence_references", table =>
        {
            table.HasCheckConstraint("ck_evidence_category", """ "Category" IN (1, 2, 3) """);
            table.HasCheckConstraint("ck_evidence_payload", """ octet_length("ProtectedPayload") > 0 """);
        });
        evidence.HasKey(row => row.Id);
        evidence.Property(row => row.Id).ValueGeneratedNever();
        evidence.HasOne<ProfileRow>().WithMany()
            .HasForeignKey(row => new { row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.OwnerId, row.Id })
            .OnDelete(DeleteBehavior.Restrict);

        var audit = modelBuilder.Entity<AccessAuditRow>();
        audit.ToTable("protected_access_audit");
        audit.HasKey(row => row.Id);
        audit.Property(row => row.Id).ValueGeneratedNever();
        audit.HasIndex(row => new { row.ProfileId, row.OccurredAt });

        var organization = modelBuilder.Entity<BrokerOrganizationRow>();
        organization.ToTable("broker_organizations");
        organization.HasKey(row => row.Id);
        organization.Property(row => row.Id).HasMaxLength(64);
        organization.Property(row => row.Document).IsRequired();

        var alias = modelBuilder.Entity<BrokerAliasRow>();
        alias.ToTable("broker_aliases");
        alias.HasKey(row => row.Key);
        alias.Property(row => row.Key).HasMaxLength(300);
        alias.HasOne<BrokerOrganizationRow>().WithMany().HasForeignKey(row => row.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        var site = modelBuilder.Entity<BrokerSiteRow>();
        site.ToTable("broker_sites");
        site.HasKey(row => row.Id);
        site.Property(row => row.Id).HasMaxLength(64);
        site.Property(row => row.Host).HasMaxLength(253);
        site.HasIndex(row => row.Host).IsUnique();
        site.HasOne<BrokerOrganizationRow>().WithMany().HasForeignKey(row => row.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);
        site.Property(row => row.Document).IsRequired();

        var run = modelBuilder.Entity<DiscoveryRunRow>();
        run.ToTable("discovery_runs");
        run.HasKey(row => new { row.OwnerId, row.ProfileId, row.SiteId, row.RequestId });
        run.HasAlternateKey(row => new { row.OwnerId, row.ProfileId, row.SiteId, row.RequestId, row.ProfileVersion });
        run.Property(row => row.SiteId).HasMaxLength(64);
        run.HasOne<ProfileRow>().WithMany().HasForeignKey(row => new { row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.OwnerId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        run.HasOne<BrokerSiteRow>().WithMany().HasForeignKey(row => row.SiteId).OnDelete(DeleteBehavior.Restrict);

        var observation = modelBuilder.Entity<DiscoveryObservationRow>();
        observation.ToTable("discovery_observations", table =>
        {
            table.HasCheckConstraint("ck_discovery_match", """ "Outcome" IN (1, 2) """);
            table.HasCheckConstraint("ck_discovery_evidence", """ octet_length("ProtectedEvidence") > 0 """);
            table.HasCheckConstraint("ck_discovery_dates", """ "SourceAsOf" IS NULL OR "SourceAsOf" <= "ObservedAt" """);
        });
        observation.HasKey(row => new { row.OwnerId, row.ProfileId, row.SiteId, row.ObservationId, row.ProfileVersion });
        observation.Property(row => row.SiteId).HasMaxLength(64);
        observation.HasOne<ProfileRow>().WithMany().HasForeignKey(row => new { row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.OwnerId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        observation.HasOne<BrokerSiteRow>().WithMany().HasForeignKey(row => row.SiteId).OnDelete(DeleteBehavior.Restrict);

        var removalCase = modelBuilder.Entity<CaseRow>();
        removalCase.ToTable("cases", table =>
            table.HasCheckConstraint("ck_cases_dates", """ "LastSeenAt" >= "FirstSeenAt" """));
        removalCase.HasKey(row => row.Id);
        removalCase.HasAlternateKey(row => new { row.Id, row.OwnerId, row.ProfileId });
        removalCase.HasIndex(row => new { row.ProfileId, row.OrganizationId }).IsUnique();
        removalCase.HasOne<ProfileRow>().WithMany().HasForeignKey(row => new { row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.OwnerId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        removalCase.HasOne<BrokerOrganizationRow>().WithMany().HasForeignKey(row => row.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        var attempt = modelBuilder.Entity<AttemptRow>();
        attempt.ToTable("attempts", table =>
        {
            table.HasCheckConstraint("ck_attempt_state", """ "Status" BETWEEN 1 AND 9 AND "Outcome" BETWEEN 0 AND 6 AND "Verification" BETWEEN 0 AND 3 """);
            table.HasCheckConstraint("ck_attempt_terminal", """ ("Status" = 9) = ("Outcome" <> 0) AND ("Status" = 9) = ("ClosedAt" IS NOT NULL) """);
            table.HasCheckConstraint("ck_attempt_dates", """ "UpdatedAt" >= "CreatedAt" AND ("ClosedAt" IS NULL OR "ClosedAt" BETWEEN "CreatedAt" AND "UpdatedAt") AND ("Verification" = 0) = ("VerifiedAt" IS NULL) AND ("VerifiedAt" IS NULL OR ("ClosedAt" IS NOT NULL AND "VerifiedAt" BETWEEN "ClosedAt" AND "UpdatedAt")) """);
            table.HasCheckConstraint("ck_attempt_sequence", """ "Generation" > 0 AND "Revision" > 0 """);
        });
        attempt.HasKey(row => row.Id);
        attempt.HasAlternateKey(row => new { row.Id, row.OwnerId, row.ProfileId });
        attempt.HasIndex(row => new { row.CaseId, row.Generation }).IsUnique();
        attempt.HasIndex(row => row.CaseId).IsUnique().HasFilter(""" "Status" <> 9 """);
        attempt.Property(row => row.Revision).IsConcurrencyToken();
        attempt.HasOne<CaseRow>().WithMany().HasForeignKey(row => new { row.CaseId, row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId, row.ProfileId }).OnDelete(DeleteBehavior.Restrict);

        var history = modelBuilder.Entity<AttemptHistoryRow>();
        history.ToTable("attempt_history");
        history.HasKey(row => new { row.AttemptId, row.Revision });
        history.HasOne<AttemptRow>().WithMany().HasForeignKey(row => row.AttemptId).OnDelete(DeleteBehavior.Restrict);
        history.HasOne<EvidenceRow>().WithMany().HasForeignKey(row => row.EvidenceId).OnDelete(DeleteBehavior.Restrict);

        var attachment = modelBuilder.Entity<CaseObservationRow>();
        attachment.ToTable("case_observations");
        attachment.HasKey(row => new { row.OwnerId, row.ProfileId, row.SiteId, row.ObservationId, row.ProfileVersion });
        attachment.HasOne<DiscoveryObservationRow>().WithMany()
            .HasForeignKey(row => new { row.OwnerId, row.ProfileId, row.SiteId, row.ObservationId, row.ProfileVersion })
            .OnDelete(DeleteBehavior.Restrict);
        attachment.HasOne<AttemptRow>().WithMany().HasForeignKey(row => new { row.AttemptId, row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId, row.ProfileId }).OnDelete(DeleteBehavior.Restrict);

        var pause = modelBuilder.Entity<PolicyPauseRow>();
        pause.ToTable("policy_pauses");
        pause.HasKey(row => row.Target);
        pause.Property(row => row.Target).HasMaxLength(64);
        pause.HasData(new PolicyPauseRow { Target = "", Paused = false });

        var controls = modelBuilder.Entity<AttemptControlRow>();
        controls.ToTable("attempt_contact_controls");
        controls.HasKey(row => row.AttemptId);
        controls.HasOne<AttemptRow>().WithMany().HasForeignKey(row => row.AttemptId).OnDelete(DeleteBehavior.Restrict);

        var policyDecision = modelBuilder.Entity<PolicyDecisionRow>();
        policyDecision.ToTable("policy_decisions", table =>
            table.HasCheckConstraint("ck_policy_simulation_reservation", """ NOT "Reserved" OR ("DryRun" AND "Reason" = 1 AND "OrganizationId" IS NOT NULL) """));
        policyDecision.HasKey(row => row.Id);
        policyDecision.HasIndex(row => new { row.Reserved, row.EvaluatedAt });
        policyDecision.HasIndex(row => new { row.AttemptId, row.Reserved });

        var intent = modelBuilder.Entity<ActionIntentRow>();
        intent.ToTable("action_intents", table =>
        {
            table.HasCheckConstraint("ck_intent_slot", """ ("Purpose" IN (1, 2) AND "Slot" = 0) OR ("Purpose" = 3 AND "Slot" IN (1, 2)) """);
            table.HasCheckConstraint("ck_intent_state", """ "State" BETWEEN 1 AND 8 AND "Revision" > 0 AND ("State" < 5 OR "SyntheticFaultExercise") """);
            table.HasCheckConstraint("ck_intent_reservation", """ "State" IN (1, 4) OR "ReservationId" IS NOT NULL """);
        });
        intent.HasKey(row => row.Id);
        intent.HasIndex(row => new { row.AttemptId, row.Slot }).IsUnique();
        intent.Property(row => row.Revision).IsConcurrencyToken();
        intent.HasOne<AttemptRow>().WithMany().HasForeignKey(row => new { row.AttemptId, row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId, row.ProfileId }).OnDelete(DeleteBehavior.Restrict);
        intent.HasOne<BrokerSiteRow>().WithMany().HasForeignKey(row => row.SiteId).OnDelete(DeleteBehavior.Restrict);
        intent.HasOne<EvidenceRow>().WithMany().HasForeignKey(row => row.PayloadId).OnDelete(DeleteBehavior.Restrict);
        intent.HasOne<PolicyDecisionRow>().WithMany().HasForeignKey(row => row.PolicyDecisionId).OnDelete(DeleteBehavior.Restrict);
        intent.HasOne<PolicyDecisionRow>().WithMany().HasForeignKey(row => row.ReservationId).OnDelete(DeleteBehavior.Restrict);

        var intentEvent = modelBuilder.Entity<IntentEventRow>();
        intentEvent.ToTable("intent_events");
        intentEvent.HasKey(row => new { row.IntentId, row.Revision });
        intentEvent.HasOne<ActionIntentRow>().WithMany().HasForeignKey(row => row.IntentId).OnDelete(DeleteBehavior.Restrict);
        intentEvent.HasOne<PolicyDecisionRow>().WithMany().HasForeignKey(row => row.PolicyDecisionId).OnDelete(DeleteBehavior.Restrict);
        intentEvent.HasOne<EvidenceRow>().WithMany().HasForeignKey(row => row.EvidenceId).OnDelete(DeleteBehavior.Restrict);

        var syntheticPlan = modelBuilder.Entity<SyntheticPlanRow>();
        syntheticPlan.ToTable("synthetic_attempt_plans");
        syntheticPlan.HasKey(row => row.AttemptId);
        syntheticPlan.HasOne<AttemptRow>().WithMany().HasForeignKey(row => new { row.AttemptId, row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId, row.ProfileId }).OnDelete(DeleteBehavior.Restrict);
        syntheticPlan.HasOne<BrokerSiteRow>().WithMany().HasForeignKey(row => row.SiteId).OnDelete(DeleteBehavior.Restrict);
        syntheticPlan.HasOne<EvidenceRow>().WithMany().HasForeignKey(row => row.PayloadId).OnDelete(DeleteBehavior.Restrict);

        var syntheticEvent = modelBuilder.Entity<SyntheticEventRow>();
        syntheticEvent.ToTable("synthetic_attempt_events", table =>
            table.HasCheckConstraint("ck_synthetic_event_kind", """ "Kind" BETWEEN 1 AND 9 AND "Sequence" > 0 """));
        syntheticEvent.HasKey(row => row.Id);
        syntheticEvent.HasIndex(row => new { row.AttemptId, row.Sequence }).IsUnique();
        syntheticEvent.HasIndex(row => new { row.AttemptId, row.ProcessedAt, row.Sequence });
        syntheticEvent.HasOne<SyntheticPlanRow>().WithMany().HasForeignKey(row => row.AttemptId).OnDelete(DeleteBehavior.Restrict);
        syntheticEvent.HasOne<EvidenceRow>().WithMany().HasForeignKey(row => row.EvidenceId).OnDelete(DeleteBehavior.Restrict);

        var mailbox = modelBuilder.Entity<OutlookMailboxRow>();
        mailbox.ToTable("outlook_fixture_mailboxes", table =>
        {
            table.HasCheckConstraint("ck_outlook_mailbox_state", """ "State" BETWEEN 1 AND 5 AND "Kind" IN (1, 2) AND "CursorRevision" >= 0 """);
            table.HasCheckConstraint("ck_outlook_mailbox_credentials", """ ("State" IN (2, 4)) = ("ProtectedCredentials" IS NOT NULL) """);
        });
        mailbox.HasKey(row => row.Id);
        mailbox.HasIndex(row => new { row.OwnerId, row.FixtureAccountId }).IsUnique();

        var submission = modelBuilder.Entity<OutlookSubmissionRow>();
        submission.ToTable("outlook_fixture_submissions", table =>
            table.HasCheckConstraint("ck_outlook_receipt", """ "Status" BETWEEN 1 AND 8 AND ("Status" = 1) = ("ProtectedReceipt" IS NOT NULL) """));
        submission.HasKey(row => row.ActionId);
        submission.Property(row => row.ReceiptMessageKey).HasMaxLength(64);
        submission.HasIndex(row => new { row.MailboxId, row.ReceiptMessageKey }).IsUnique();
        submission.HasOne<OutlookMailboxRow>().WithMany().HasForeignKey(row => row.MailboxId).OnDelete(DeleteBehavior.Restrict);
        submission.HasOne<ActionIntentRow>().WithMany().HasForeignKey(row => row.ActionId).OnDelete(DeleteBehavior.Restrict);

        var incoming = modelBuilder.Entity<IncomingFixtureRow>();
        incoming.ToTable("outlook_fixture_incoming", table =>
        {
            table.HasCheckConstraint("ck_outlook_incoming_disposition", """ "Disposition" BETWEEN 1 AND 6 AND ("Classification" IS NULL OR "Classification" BETWEEN 1 AND 8) """);
            table.HasCheckConstraint("ck_outlook_incoming_evidence", """ ("Disposition" IN (4, 5, 6)) = ("EvidenceId" IS NOT NULL) AND ("ActionId" IS NOT NULL OR "Disposition" = 1) """);
        });
        incoming.HasKey(row => row.Id);
        incoming.Property(row => row.MessageKey).HasMaxLength(64);
        incoming.Property(row => row.Fingerprint).HasMaxLength(64);
        incoming.HasIndex(row => new { row.MailboxId, row.MessageKey }).IsUnique();
        incoming.HasOne<OutlookMailboxRow>().WithMany().HasForeignKey(row => row.MailboxId).OnDelete(DeleteBehavior.Restrict);
        incoming.HasOne<OutlookSubmissionRow>().WithMany().HasForeignKey(row => row.ActionId).OnDelete(DeleteBehavior.Restrict);
        incoming.HasOne<EvidenceRow>().WithMany().HasForeignKey(row => row.EvidenceId).OnDelete(DeleteBehavior.Restrict);

        var runObservation = modelBuilder.Entity<DiscoveryRunObservationRow>();
        runObservation.ToTable("discovery_run_observations");
        runObservation.HasKey(row => new { row.OwnerId, row.ProfileId, row.SiteId, row.RequestId, row.ProfileVersion, row.ObservationId });
        runObservation.HasOne<DiscoveryRunRow>().WithMany()
            .HasForeignKey(row => new { row.OwnerId, row.ProfileId, row.SiteId, row.RequestId, row.ProfileVersion })
            .HasPrincipalKey(row => new { row.OwnerId, row.ProfileId, row.SiteId, row.RequestId, row.ProfileVersion }).OnDelete(DeleteBehavior.Restrict);
        runObservation.HasOne<DiscoveryObservationRow>().WithMany()
            .HasForeignKey(row => new { row.OwnerId, row.ProfileId, row.SiteId, row.ObservationId, row.ProfileVersion }).OnDelete(DeleteBehavior.Restrict);

        var notificationSettings = modelBuilder.Entity<NotificationSettingsRow>();
        notificationSettings.ToTable("fixture_notification_settings", table =>
            table.HasCheckConstraint("ck_notification_calendar", """ "DailyMinute" BETWEEN 0 AND 1439 AND "WeeklyDay" BETWEEN 0 AND 6 """));
        notificationSettings.HasKey(row => row.OwnerId);
        notificationSettings.Property(row => row.FixtureRecipient).HasMaxLength(254);
        notificationSettings.Property(row => row.TimeZoneId).HasMaxLength(100);
        var digest = modelBuilder.Entity<NotificationDigestRow>();
        digest.ToTable("fixture_notification_digests", table =>
        {
            table.HasCheckConstraint("ck_digest_state", """ "Kind" BETWEEN 1 AND 3 AND "State" BETWEEN 1 AND 4 AND ("State" = 1) = ("CompletedAt" IS NULL) """);
            table.HasCheckConstraint("ck_digest_counts", """ "PendingActions" >= 0 AND "ExpiringActions" BETWEEN 0 AND "PendingActions" AND "Removed" >= 0 AND "NoRecord" >= 0 AND "OtherClosed" >= 0 AND "EscalationReviewCases" >= 0 """);
        });
        digest.HasKey(row => row.Id);
        digest.HasAlternateKey(row => new { row.Id, row.OwnerId });
        digest.Property(row => row.PeriodKey).HasMaxLength(32);
        digest.HasIndex(row => new { row.OwnerId, row.Kind, row.PeriodKey }).IsUnique();
        var urgency = modelBuilder.Entity<NotificationUrgencyRow>();
        urgency.ToTable("fixture_notification_urgency");
        urgency.HasKey(row => row.ActionId);
        urgency.HasOne<PendingActionRow>().WithMany().HasForeignKey(row => new { row.ActionId, row.OwnerId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId }).OnDelete(DeleteBehavior.Restrict);
        urgency.HasOne<NotificationDigestRow>().WithMany().HasForeignKey(row => new { row.DigestId, row.OwnerId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId }).OnDelete(DeleteBehavior.Restrict);

        var agentUsage = modelBuilder.Entity<AgentUsageRow>();
        agentUsage.ToTable("agent_usage", table =>
        {
            table.HasCheckConstraint("ck_agent_kind", """ "Kind" IN (1, 2, 4) AND "Status" BETWEEN 3 AND 10 """);
            table.HasCheckConstraint("ck_agent_reservation", """ "Reserved" = ("Status" <> 4) AND ("CompletedAt" IS NULL) = ("Status" = 3) """);
            table.HasCheckConstraint("ck_agent_usage_tokens", """ ("InputTokens" IS NULL AND "CachedInputTokens" IS NULL AND "OutputTokens" IS NULL AND "ReasoningOutputTokens" IS NULL) OR ("InputTokens" IS NOT NULL AND "CachedInputTokens" IS NOT NULL AND "OutputTokens" IS NOT NULL AND "ReasoningOutputTokens" IS NOT NULL AND "InputTokens" BETWEEN 0 AND 100000000 AND "OutputTokens" BETWEEN 0 AND 100000000 AND "CachedInputTokens" BETWEEN 0 AND "InputTokens" AND "ReasoningOutputTokens" BETWEEN 0 AND "OutputTokens") """);
            table.HasCheckConstraint("ck_agent_proposal", """ ("Recommendation" IS NOT NULL) = ("Status" = 5) AND ("Reason" IS NOT NULL) = ("Status" = 5) AND ("Recommendation" IS NULL OR "Recommendation" BETWEEN 1 AND 3) AND ("Reason" IS NULL OR "Reason" BETWEEN 1 AND 3) """);
        });
        agentUsage.HasKey(row => row.Id);
        agentUsage.HasIndex(row => new { row.Reserved, row.RequestedAt });
        agentUsage.HasIndex(row => new { row.OwnerId, row.ProfileId, row.RequestedAt });
        agentUsage.HasOne<AttemptRow>().WithMany().HasForeignKey(row => new { row.AttemptId, row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId, row.ProfileId }).OnDelete(DeleteBehavior.Restrict);
        agentUsage.HasOne<SyntheticPlanRow>().WithMany().HasForeignKey(row => row.AttemptId).OnDelete(DeleteBehavior.Restrict);

        var browserTask = modelBuilder.Entity<BrowserTaskRow>();
        browserTask.ToTable("fixture_browser_tasks", table =>
        {
            table.HasCheckConstraint("ck_browser_task_kind", """ "Scenario" BETWEEN 1 AND 4 AND "State" BETWEEN 1 AND 7 """);
            table.HasCheckConstraint("ck_browser_task_lease", """ ("CredentialDigest" IS NULL) = ("LeaseUntil" IS NULL) AND ("LeaseUntil" IS NULL OR "LeaseUntil" <= "ExpiresAt") AND ("CredentialDigest" IS NULL OR octet_length("CredentialDigest") = 32) AND ("State" <> 2 OR "CredentialDigest" IS NOT NULL) """);
        });
        browserTask.HasKey(row => row.Id);
        browserTask.HasIndex(row => new { row.OwnerId, row.ProfileId });
        browserTask.HasOne<AttemptRow>().WithMany().HasForeignKey(row => new { row.AttemptId, row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId, row.ProfileId }).OnDelete(DeleteBehavior.Restrict);
        browserTask.HasOne<SyntheticPlanRow>().WithMany().HasForeignKey(row => row.AttemptId).OnDelete(DeleteBehavior.Restrict);

        var pendingAction = modelBuilder.Entity<PendingActionRow>();
        pendingAction.ToTable("pending_actions", table =>
        {
            table.HasCheckConstraint("ck_pending_action_type", """ "Kind" BETWEEN 1 AND 6 AND ("Kind" <> 5 OR "EvidenceId" IS NOT NULL) """);
            table.HasCheckConstraint("ck_pending_action_dates", """ "ExpiresAt" > "CreatedAt" AND ("Decision" IS NULL) = ("ResolvedAt" IS NULL) AND ("Decision" IS NULL OR "Decision" IN (1, 2)) AND ("ResolvedAt" IS NULL OR ("ResolvedAt" >= "CreatedAt" AND "ResolvedAt" < "ExpiresAt")) AND ("ConsumedAt" IS NULL OR ("Decision" IS NOT NULL AND "Decision" = 1 AND "ConsumedAt" >= "ResolvedAt" AND "ConsumedAt" < "ExpiresAt")) """);
        });
        pendingAction.HasKey(row => row.Id);
        pendingAction.HasAlternateKey(row => new { row.Id, row.OwnerId });
        pendingAction.HasIndex(row => new { row.OwnerId, row.CreatedAt });
        pendingAction.HasIndex(row => new { row.AttemptId, row.ConsumedAt });
        pendingAction.Property(row => row.Destination).HasMaxLength(2048);
        pendingAction.HasOne<AttemptRow>().WithMany().HasForeignKey(row => new { row.AttemptId, row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId, row.ProfileId }).OnDelete(DeleteBehavior.Restrict);
        pendingAction.HasOne<SyntheticPlanRow>().WithMany().HasForeignKey(row => row.AttemptId).OnDelete(DeleteBehavior.Restrict);
        pendingAction.HasOne<BrokerSiteRow>().WithMany().HasForeignKey(row => row.SiteId).OnDelete(DeleteBehavior.Restrict);
        pendingAction.HasOne<EvidenceRow>().WithMany().HasForeignKey(row => new { row.EvidenceId, row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId, row.ProfileId }).OnDelete(DeleteBehavior.Restrict);

        var recurrence = modelBuilder.Entity<RecurrenceRow>();
        recurrence.ToTable("recurrence_incidents", table =>
            table.HasCheckConstraint("ck_recurrence_order", """ "VerifiedAt" < "SourceAsOf" AND "SourceAsOf" <= "ObservedAt" AND "PriorAttemptId" <> "AttemptId" """));
        recurrence.HasKey(row => row.AttemptId);
        recurrence.HasIndex(row => row.PriorAttemptId).IsUnique();
        recurrence.HasIndex(row => row.CaseId);
        recurrence.HasOne<CaseRow>().WithMany().HasForeignKey(row => new { row.CaseId, row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId, row.ProfileId }).OnDelete(DeleteBehavior.Restrict);
        recurrence.HasOne<AttemptRow>().WithMany().HasForeignKey(row => new { row.AttemptId, row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId, row.ProfileId }).OnDelete(DeleteBehavior.Restrict);
        recurrence.HasOne<AttemptRow>().WithMany().HasForeignKey(row => new { row.PriorAttemptId, row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId, row.ProfileId }).OnDelete(DeleteBehavior.Restrict);
        recurrence.HasOne<DiscoveryObservationRow>().WithMany()
            .HasForeignKey(row => new { row.OwnerId, row.ProfileId, row.SiteId, row.ObservationId, row.ProfileVersion })
            .OnDelete(DeleteBehavior.Restrict);
        evidence.HasAlternateKey(row => new { row.Id, row.OwnerId, row.ProfileId });
        recurrence.HasOne<EvidenceRow>().WithMany().HasForeignKey(row => new { row.PriorAbsenceId, row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.Id, row.OwnerId, row.ProfileId }).OnDelete(DeleteBehavior.Restrict);

        var schedule = modelBuilder.Entity<ScanScheduleRow>();
        schedule.ToTable("fixture_scan_schedules", table =>
        {
            table.HasCheckConstraint("ck_scan_cadence", """ "Cadence" BETWEEN 1 AND 5 AND "MinimumScanDays" BETWEEN 1 AND 365 AND "AbsenceStreak" BETWEEN 0 AND 3 """);
            table.HasCheckConstraint("ck_scan_request", """ ("PendingRequest" IS NULL) = ("ClaimedAt" IS NULL) AND ("LastRequest" IS NULL) = ("LastCompletedAt" IS NULL) AND ("LastRequest" IS NULL) = ("LastOutcome" IS NULL) """);
        });
        schedule.HasKey(row => new { row.OwnerId, row.ProfileId, row.SiteId });
        schedule.HasOne<ProfileRow>().WithMany().HasForeignKey(row => new { row.OwnerId, row.ProfileId })
            .HasPrincipalKey(row => new { row.OwnerId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        schedule.HasOne<BrokerSiteRow>().WithMany().HasForeignKey(row => row.SiteId).OnDelete(DeleteBehavior.Restrict);
        schedule.HasIndex(row => row.NextDueAt);
    }
}
