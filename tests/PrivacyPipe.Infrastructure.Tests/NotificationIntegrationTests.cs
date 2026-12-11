using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Notifications;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Notifications;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Review;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
[DoNotParallelize]
public sealed class NotificationIntegrationTests
{
    [TestMethod]
    public async Task ConcurrentDigestsAndUrgencyDeduplicateAndFailureLeavesCasesIndependent()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var db = await TestDatabase.OpenVerifiedAsync(ct);
        await using var other = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var clock = new WorkflowFixture.Clock(new(2021, 1, 4, 15, 0, 0, TimeSpan.Zero)); // Monday 10:00 local.
        var owner = new OperatorId(Guid.NewGuid());
        var evidence = new ProtectedEvidenceStore(db, protector, clock);
        var workflow = new SyntheticAttemptStore(db, clock, new(globalDaily: 100));
        async Task<SyntheticAttemptPlan> Start(string suffix, OperatorId operatorId)
        {
            var fixture = await WorkflowFixture.CreateAsync(db, clock, suffix, ct, assignedOwner: operatorId);
            var payload = (await evidence.AddAsync(fixture.Owner, fixture.Profile, EvidenceCategory.Correspondence, "synthetic-notification-reference", ct))!.Value;
            var plan = new SyntheticAttemptPlan(fixture.Owner, fixture.Profile, fixture.Attempt, fixture.Site, fixture.Channel, payload);
            Assert.IsTrue(await workflow.RegisterAsync(plan, ct));
            Assert.AreEqual(AttemptStatus.AwaitingResponse, (await workflow.TickAsync(plan.Attempt, ct)).Status);
            return plan;
        }
        var first = await Start("notification-pending", owner);
        var second = await Start("notification-closed", owner);
        var queue = new PendingActionStore(db, clock);
        var due = clock.Now.AddHours(20);
        var action = await queue.RequestAsync(owner, first.Profile, first.Attempt,
            new(Guid.NewGuid(), PendingActionKind.IdentityVerification, null, due), ct);
        Assert.IsNotNull(action);
        Assert.AreEqual(AttemptStatus.AwaitingAction, (await workflow.TickAsync(first.Attempt, ct)).Status);
        var response = (await evidence.AddAsync(owner, second.Profile, EvidenceCategory.Correspondence, "synthetic-no-record", ct))!.Value;
        Assert.IsTrue(await workflow.QueueEventAsync(owner, second.Profile, second.Attempt, new(Guid.NewGuid(), SyntheticEventKind.NoRecord, response), ct));
        Assert.AreEqual(AttemptOutcome.NoRecord, (await workflow.TickAsync(second.Attempt, ct)).Outcome);

        var journal = new FixtureNotificationJournal(db, clock);
        var parallelJournal = new FixtureNotificationJournal(other, clock);
        var notifier = new FailsDailyNotifier();
        var coordinator = new NotificationCoordinator(journal, notifier);
        var concurrent = new NotificationCoordinator(parallelJournal, notifier);
        Assert.IsEmpty(await coordinator.RunDueAsync(owner, ct));
        await journal.ConfigureAsync(owner, new(true, null, "America/New_York", new(9, 0), DayOfWeek.Monday), ct);
        Assert.IsEmpty(await coordinator.RunDueAsync(owner, ct));
        Assert.AreEqual(0, notifier.Delivered.Count);

        const string recipient = "digest@operator.fixture.invalid";
        await journal.ConfigureAsync(owner, new(true, recipient, "America/New_York", new(9, 0), DayOfWeek.Monday), ct);
        Assert.IsEmpty(await new NotificationCoordinator(journal, null).RunDueAsync(owner, ct));
        var runs = await Task.WhenAll(coordinator.RunDueAsync(owner, ct), concurrent.RunDueAsync(owner, ct));
        var receipts = runs.SelectMany(result => result).ToArray();
        Assert.AreEqual(3, receipts.Length);
        Assert.AreEqual(3, notifier.Delivered.Count);
        Assert.AreEqual(NotificationState.Failed, receipts.Single(item => item.Summary.Kind == NotificationKind.DailyActions).State);
        var weekly = receipts.Single(item => item.Summary.Kind == NotificationKind.WeeklyStatus).Summary;
        Assert.AreEqual(1, weekly.NoRecord);
        Assert.AreEqual(0, weekly.Removed);
        Assert.AreEqual(1, weekly.PendingActions);
        Assert.AreEqual(1, weekly.ExpiringActions);
        var urgent = receipts.Single(item => item.Summary.Kind == NotificationKind.UrgentReview);
        Assert.AreEqual(1, urgent.Summary.ExpiringActions);
        foreach (var notification in notifier.Delivered)
        {
            var json = JsonSerializer.Serialize(notification);
            Assert.DoesNotContain(recipient, json);
            Assert.DoesNotContain(first.Profile.Value.ToString(), json);
            Assert.DoesNotContain(action.Notice.Id.ToString(), json);
            Assert.DoesNotContain("Synthetic Workflow", json);
        }
        Assert.IsEmpty(await concurrent.RunDueAsync(owner, ct));
        Assert.IsEmpty(await coordinator.RunDueAsync(new(Guid.NewGuid()), ct));

        // Next day before configured local time, the still-pending urgent action is not mailed again.
        clock.Now = clock.Now.AddHours(18);
        Assert.IsEmpty(await coordinator.RunDueAsync(owner, ct));
        clock.Now = clock.Now.AddHours(6);
        var nextDay = await coordinator.RunDueAsync(owner, ct);
        Assert.AreEqual(NotificationKind.DailyActions, nextDay.Single().Summary.Kind);
        var nextUrgent = await queue.RequestAsync(owner, first.Profile, first.Attempt,
            new(Guid.NewGuid(), PendingActionKind.Paperwork, null, clock.Now.AddHours(5)), ct);
        Assert.IsNotNull(nextUrgent);
        Assert.AreEqual(NotificationKind.UrgentReview, (await coordinator.RunDueAsync(owner, ct)).Single().Summary.Kind);
        Assert.IsEmpty(await concurrent.RunDueAsync(owner, ct));

        // Failed or absent notifier is independent of current synthetic attempts.
        var done = (await evidence.AddAsync(owner, first.Profile, EvidenceCategory.Correspondence, "synthetic-no-record", ct))!.Value;
        Assert.IsTrue(await workflow.QueueEventAsync(owner, first.Profile, first.Attempt, new(Guid.NewGuid(), SyntheticEventKind.NoRecord, done), ct));
        Assert.AreEqual(AttemptOutcome.NoRecord, (await workflow.TickAsync(first.Attempt, ct)).Outcome);
        Assert.AreEqual(5, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM privacypipe.fixture_notification_digests WHERE "OwnerId"={owner.Value}
            """).SingleAsync(ct));
    }

    private sealed class FailsDailyNotifier : IFixtureNotifier
    {
        public List<FixtureNotification> Delivered { get; } = [];
        public Task<NotificationState> DeliverAsync(FixtureNotification notification, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Delivered.Add(notification);
            return Task.FromResult(notification.Summary.Kind == NotificationKind.DailyActions
                ? NotificationState.Failed : NotificationState.DeliveredFixture);
        }
    }
}
