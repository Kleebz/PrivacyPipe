using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Workflows;
using PrivacyPipe.Worker;
using PrivacyPipe.Workflows;
using Temporalio.Api.Enums.V1;
using Temporalio.Api.WorkflowService.V1;
using Temporalio.Client;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
[TestCategory("TemporalIntegration")]
public sealed class TemporalAttemptIntegrationTests
{
    private const string Site = "workflow-temporal-restart";

    [TestMethod]
    public async Task PersistedPlanAndSignalSurviveWorkerOutage()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        var clock = new WorkflowFixture.Clock(DateTimeOffset.UtcNow);
        var request = await WorkflowFixture.CreateAsync(context, clock, "temporal-restart", ct);
        using var keys = TestProtectionKeys.Create();
        var evidence = new ProtectedEvidenceStore(context, new AuthenticatedPayloadProtector(keys), clock);
        var payload = (await evidence.AddAsync(request.Owner, request.Profile, EvidenceCategory.Correspondence, "synthetic-temporal-payload", ct))!.Value;
        var response = (await evidence.AddAsync(request.Owner, request.Profile, EvidenceCategory.Correspondence, "synthetic-temporal-no-record", ct))!.Value;
        var store = new SyntheticAttemptStore(context, clock, new());
        Assert.IsTrue(await store.RegisterAsync(new(request.Owner, request.Profile, request.Attempt, request.Site, request.Channel, payload), ct));

        var client = await LocalTemporal.FromEnvironment().ConnectAsync(ct);
        var gateway = new SyntheticWorkflowClient(client);
        var handle = await gateway.EnsureStartedAsync(request.Attempt);
        Assert.AreEqual(handle.Id, (await gateway.EnsureStartedAsync(request.Attempt)).Id);
        using (var stop = CancellationTokenSource.CreateLinkedTokenSource(ct))
        using (var worker = LocalTemporal.CreateSyntheticWorker(client, SyntheticActivities.ForIsolatedTests()))
        {
            var running = worker.ExecuteAsync(stop.Token);
            try
            {
                // Observe durable app state, not time-based sleeps or mocked output.
                while ((AttemptStatus)await context.Database.SqlQuery<int>($"""
                    SELECT "Status" AS "Value" FROM privacypipe.attempts WHERE "Id" = {request.Attempt.Value}
                    """).SingleAsync(ct) != AttemptStatus.AwaitingResponse)
                    await Task.Delay(50, ct);
            }
            finally
            {
                await stop.CancelAsync();
                await Assert.ThrowsAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(15)));
            }
        }

        var evt = new SyntheticAttemptEvent(Guid.NewGuid(), SyntheticEventKind.NoRecord, response);
        Assert.IsTrue(await store.QueueEventAsync(request.Owner, request.Profile, request.Attempt, evt, ct));
        Assert.IsTrue(await store.QueueEventAsync(request.Owner, request.Profile, request.Attempt, evt, ct));
        await gateway.WakeAsync(request.Attempt);
        await gateway.WakeAsync(request.Attempt);
        Assert.AreEqual((int)AttemptStatus.AwaitingResponse, await context.Database.SqlQuery<int>($"""
            SELECT "Status" AS "Value" FROM privacypipe.attempts WHERE "Id" = {request.Attempt.Value}
            """).SingleAsync(ct));
    }

    [TestMethod]
    [TestCategory("AfterRestart")]
    public async Task TemporalAndAppDatabaseRestartConvergeToSingleNoRecordOutcome()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        var attempt = new AttemptId(await context.Database.SqlQuery<Guid>($"""
            SELECT "AttemptId" AS "Value" FROM privacypipe.synthetic_attempt_plans WHERE "SiteId" = {Site}
            """).SingleAsync(ct));
        var client = await LocalTemporal.FromEnvironment().ConnectAsync(ct);
        var gateway = new SyntheticWorkflowClient(client);
        var handle = await gateway.EnsureStartedAsync(attempt);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var worker = LocalTemporal.CreateSyntheticWorker(client, SyntheticActivities.ForIsolatedTests());
        var running = worker.ExecuteAsync(stop.Token);
        try
        {
            var result = await handle.GetResultAsync().WaitAsync(ct);
            Assert.AreEqual(AttemptOutcome.NoRecord, result.Outcome);
            Assert.AreEqual(AttemptStatus.Closed, result.Status);
            Assert.AreEqual((int)AttemptOutcome.NoRecord, await context.Database.SqlQuery<int>($"""
                SELECT "Outcome" AS "Value" FROM privacypipe.attempts WHERE "Id" = {attempt.Value}
                """).SingleAsync(ct));
            Assert.AreEqual(1, await context.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM privacypipe.policy_decisions WHERE "AttemptId" = {attempt.Value} AND "Reserved"
                """).SingleAsync(ct));
            Assert.AreEqual(1, await context.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM privacypipe.synthetic_attempt_events WHERE "AttemptId" = {attempt.Value} AND "ProcessedAt" IS NOT NULL
                """).SingleAsync(ct));

            var history = (await client.Connection.WorkflowService.GetWorkflowExecutionHistoryAsync(new GetWorkflowExecutionHistoryRequest
            {
                Namespace = "privacypipe-test",
                Execution = new Temporalio.Api.Common.V1.WorkflowExecution { WorkflowId = handle.Id },
            }, new RpcOptions { Timeout = TimeSpan.FromSeconds(5), CancellationToken = ct })).History;
            var started = history.Events.Single(evt => evt.EventType == EventType.WorkflowExecutionStarted).WorkflowExecutionStartedEventAttributes;
            StringAssert.StartsWith(started.Identity, "privacypipe-local-");
            Assert.IsTrue(started.Memo is null || started.Memo.Fields.Count == 0);
            Assert.IsTrue(started.SearchAttributes is null || started.SearchAttributes.IndexedFields.Count == 0);
            Assert.AreEqual(attempt.Value, System.Text.Json.JsonSerializer.Deserialize<Guid>(started.Input.Payloads_.Single().Data.Span));
            foreach (var item in history.Events.Where(evt => evt.EventType == EventType.ActivityTaskScheduled))
                Assert.AreEqual(attempt.Value, System.Text.Json.JsonSerializer.Deserialize<Guid>(item.ActivityTaskScheduledEventAttributes.Input.Payloads_.Single().Data.Span));
            foreach (var item in history.Events.Where(evt => evt.EventType == EventType.ActivityTaskCompleted))
            {
                var status = System.Text.Json.JsonSerializer.Deserialize<SyntheticProgress>(item.ActivityTaskCompletedEventAttributes.Result.Payloads_.Single().Data.Span);
                Assert.IsNotNull(status);
                Assert.IsTrue(Enum.IsDefined(status.Status) && Enum.IsDefined(status.Outcome));
            }
            foreach (var item in history.Events.Where(evt => evt.EventType == EventType.WorkflowExecutionSignaled))
                Assert.IsTrue(item.WorkflowExecutionSignaledEventAttributes.Input is null || item.WorkflowExecutionSignaledEventAttributes.Input.Payloads_.Count == 0);
            Assert.IsFalse(history.Events.Any(evt => evt.EventType == EventType.ActivityTaskFailed));
        }
        finally
        {
            await stop.CancelAsync();
            await Assert.ThrowsAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(15)));
        }
    }
}
