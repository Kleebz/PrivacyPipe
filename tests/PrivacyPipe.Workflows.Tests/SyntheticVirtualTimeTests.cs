using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Workflows;
using Temporalio.Activities;
using Temporalio.Api.Enums.V1;
using Temporalio.Api.WorkflowService.V1;
using Temporalio.Client;
using Temporalio.Exceptions;
using Temporalio.Testing;
using Temporalio.Worker;

namespace PrivacyPipe.Workflows.Tests;

[TestClass]
[TestCategory("Integration")]
[TestCategory("VirtualTime")]
public sealed class SyntheticVirtualTimeTests
{
    private static async Task<WorkflowEnvironment> EnvironmentAsync()
    {
        string path = System.Environment.GetEnvironmentVariable("PRIVACYPIPE_TEMPORAL_TEST_SERVER_PATH")
            ?? throw new InvalidOperationException("Run scripts/test-workflow-time.sh using the verified cached test server.");
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
            throw new InvalidOperationException("Cached test server unavailable.");
        return await WorkflowEnvironment.StartTimeSkippingAsync(new WorkflowEnvironmentStartTimeSkippingOptions
        {
            TestServer = new TestServerOptions { ExistingPath = path, StartupTimeout = TimeSpan.FromSeconds(20) },
        });
    }

    [TestMethod]
    public async Task SignalsBeforeAndAfterWaitAndDuplicateStartsAreSafe()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var env = await EnvironmentAsync();
        var fixture = new SignalActivity();
        using var worker = new TemporalWorker(env.Client, new TemporalWorkerOptions(SyntheticAttemptContract.Queue)
            .AddWorkflow<SyntheticAttemptWorkflow>().AddAllActivities(fixture));
        await worker.ExecuteAsync(async () =>
        {
            var gateway = new SyntheticWorkflowClient(env.Client);
            var attempt = new AttemptId(Guid.NewGuid());
            var first = await gateway.EnsureStartedAsync(attempt);
            var duplicate = await gateway.EnsureStartedAsync(attempt);
            Assert.AreEqual(first.Id, duplicate.Id);
            await fixture.Entered.Task.WaitAsync(ct);
            fixture.Response = true;
            await gateway.WakeAsync(attempt);
            await gateway.WakeAsync(attempt);
            fixture.Release.TrySetResult();
            var result = await first.GetResultAsync().WaitAsync(ct);
            Assert.AreEqual(AttemptOutcome.NoRecord, result.Outcome);
            Assert.AreEqual(2, fixture.Calls);

            // A fresh execution waits on a durable timer; a later signal interrupts the wait.
            fixture.Reset();
            var second = new AttemptId(Guid.NewGuid());
            var waiting = await gateway.EnsureStartedAsync(second);
            await fixture.Entered.Task.WaitAsync(ct);
            fixture.Release.TrySetResult();
            await WaitForTimerAsync(env.Client, waiting.Id, ct);
            fixture.Response = true;
            await gateway.WakeAsync(second);
            Assert.AreEqual(AttemptOutcome.NoRecord, (await waiting.GetResultAsync().WaitAsync(ct)).Outcome);
            Assert.AreEqual(2, fixture.Calls);
        }, ct);
    }

    [TestMethod]
    public async Task VirtualTimeAdvancesThroughDeadlineAndRetry()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var env = await EnvironmentAsync();
        var fixture = new DeadlineActivity(env);
        using var worker = new TemporalWorker(env.Client, new TemporalWorkerOptions(SyntheticAttemptContract.Queue)
            .AddWorkflow<SyntheticAttemptWorkflow>().AddAllActivities(fixture));
        await worker.ExecuteAsync(async () =>
        {
            var handle = await new SyntheticWorkflowClient(env.Client).EnsureStartedAsync(new(Guid.NewGuid()));
            var result = await handle.GetResultAsync().WaitAsync(ct);
            Assert.AreEqual(AttemptOutcome.Unresolved, result.Outcome);
            Assert.IsTrue(fixture.Calls > 2);
            Assert.IsTrue(fixture.ObservedDeadline >= fixture.Due);
            Assert.IsTrue(fixture.Retried);
        }, ct);
    }

    [TestMethod]
    public async Task CancellationPersistsViaShieldedActivity()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var env = await EnvironmentAsync();
        var fixture = new SignalActivity();
        using var worker = new TemporalWorker(env.Client, new TemporalWorkerOptions(SyntheticAttemptContract.Queue)
            .AddWorkflow<SyntheticAttemptWorkflow>().AddAllActivities(fixture));
        await worker.ExecuteAsync(async () =>
        {
            var handle = await new SyntheticWorkflowClient(env.Client).EnsureStartedAsync(new(Guid.NewGuid()));
            await fixture.Entered.Task.WaitAsync(ct);
            fixture.Release.TrySetResult();
            await WaitForTimerAsync(env.Client, handle.Id, ct);
            await handle.CancelAsync();
            var failure = await Assert.ThrowsExactlyAsync<WorkflowFailedException>(() => handle.GetResultAsync().WaitAsync(ct));
            Assert.IsInstanceOfType<CanceledFailureException>(failure.InnerException);
            Assert.IsTrue(fixture.Cancelled);
        }, ct);
    }

    private static async Task WaitForTimerAsync(ITemporalClient client, string id, CancellationToken ct)
    {
        while (true)
        {
            var result = await client.Connection.WorkflowService.GetWorkflowExecutionHistoryAsync(new GetWorkflowExecutionHistoryRequest
            {
                Namespace = client.Options.Namespace,
                Execution = new Temporalio.Api.Common.V1.WorkflowExecution { WorkflowId = id },
            }, new RpcOptions { Timeout = TimeSpan.FromSeconds(5), CancellationToken = ct });
            if (result.History.Events.Any(evt => evt.EventType == EventType.TimerStarted)) return;
            await Task.Delay(20, ct);
        }
    }

    private sealed class SignalActivity
    {
        public TaskCompletionSource Entered { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public volatile bool Response;
        public bool Cancelled { get; private set; }
        public int Calls { get; private set; }

        public void Reset()
        {
            Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Calls = 0;
            Response = false;
        }

        [Activity(SyntheticAttemptContract.TickActivity)]
        public async Task<SyntheticProgress> TickAsync(Guid attempt)
        {
            Calls++;
            bool response = Response;
            if (Calls == 1)
            {
                Entered.TrySetResult();
                await Release.Task;
            }
            return response ? new(AttemptStatus.Closed, AttemptOutcome.NoRecord, null)
                : new(AttemptStatus.AwaitingResponse, AttemptOutcome.None, null);
        }

        [Activity(SyntheticAttemptContract.CancelActivity)]
        public SyntheticProgress Cancel(Guid attempt)
        {
            Cancelled = true;
            return new(AttemptStatus.Closed, AttemptOutcome.Cancelled, null);
        }
    }

    private sealed class DeadlineActivity(WorkflowEnvironment env)
    {
        public int Calls { get; private set; }
        public bool Retried { get; private set; }
        public DateTimeOffset Due { get; private set; }
        public DateTimeOffset ObservedDeadline { get; private set; }

        [Activity(SyntheticAttemptContract.TickActivity)]
        public async Task<SyntheticProgress> TickAsync(Guid attempt)
        {
            Calls++;
            if (Calls == 1) throw new ApplicationFailureException("Synthetic retry fixture.");
            Retried = true;
            DateTimeOffset now = await env.GetCurrentTimeAsync();
            if (Due == default) Due = now.AddDays(14);
            if (now < Due) return new(AttemptStatus.AwaitingResponse, AttemptOutcome.None, Due);
            ObservedDeadline = now;
            return new(AttemptStatus.Closed, AttemptOutcome.Unresolved, null);
        }
    }
}
