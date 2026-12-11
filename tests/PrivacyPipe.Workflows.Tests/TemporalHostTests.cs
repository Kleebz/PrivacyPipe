using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Worker;
using PrivacyPipe.Workflows;
using Temporalio.Api.Enums.V1;
using Temporalio.Api.History.V1;
using Temporalio.Api.WorkflowService.V1;
using Temporalio.Client;

[assembly: DoNotParallelize]

namespace PrivacyPipe.Workflows.Tests;

[TestClass]
public sealed class TemporalHostTests
{
    private static readonly Guid First = new("11111111-0013-4000-8000-000000000001");
    private static readonly Guid Restart = new("11111111-0013-4000-8000-000000000002");

    [TestMethod]
    public void InvalidConfigurationAndMissingCredentialsAreRejected()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => LocalTemporal.Load("0", "privacypipe-local", "/not-present"));
        Assert.ThrowsExactly<InvalidOperationException>(() => LocalTemporal.Load("7233", "other", "/not-present"));
        Assert.ThrowsExactly<InvalidOperationException>(() => LocalTemporal.Load("7233", "privacypipe-local", null));
        string nonexistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.ThrowsExactly<InvalidOperationException>(() => LocalTemporal.Load("7233", "privacypipe-local", nonexistent));
    }

    [TestMethod]
    [TestCategory("Integration")]
    public async Task OfflineQueueCompletesAndWorkerOutagePreservesSignal()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = timeout.Token;
        var client = await ConnectTestAsync(ct);
        string port = Environment.GetEnvironmentVariable("PRIVACYPIPE_TEMPORAL_PORT")!;
        var ca = await File.ReadAllBytesAsync(Path.Combine(Environment.GetEnvironmentVariable("PRIVACYPIPE_TEMPORAL_SECRET_DIR")!, "ca.pem"), ct);
        // TLS trust alone is not authentication. The server must reject a client lacking the keypair.
        var rejected = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
        {
            var anonymous = await TemporalClient.ConnectAsync(new($"127.0.0.1:{port}")
            {
                Namespace = "privacypipe-test",
                Tls = new TlsOptions { Domain = "temporal", ServerRootCACert = ca },
            }).WaitAsync(TimeSpan.FromSeconds(15), ct);
            await anonymous.Connection.CheckHealthAsync(options: new RpcOptions { Timeout = TimeSpan.FromSeconds(5) });
        });
        Assert.IsTrue(rejected.Message.Contains("CertificateRequired", StringComparison.Ordinal) ||
            rejected.Message.Contains("connection closed", StringComparison.Ordinal));
        Assert.IsTrue(await client.Connection.CheckHealthAsync(options: new RpcOptions { Timeout = TimeSpan.FromSeconds(5) }));

        var first = await StartAsync(client, First);
        var second = await StartAsync(client, Restart);
        var offline = await HistoryAsync(client, First, ct);
        Assert.IsTrue(offline.Events.Any(evt => evt.EventType == EventType.WorkflowTaskScheduled));
        Assert.IsFalse(offline.Events.Any(evt => evt.EventType == EventType.WorkflowTaskStarted));
        await first.SignalAsync(workflow => workflow.ReleaseAsync());

        using (var stopped = CancellationTokenSource.CreateLinkedTokenSource(ct))
        using (var worker = LocalTemporal.CreateWorker(client))
        {
            var running = worker.ExecuteAsync(stopped.Token);
            try
            {
                Assert.AreEqual(First, await first.GetResultAsync().WaitAsync(ct));
                await WaitForEventAsync(client, Restart, EventType.WorkflowTaskCompleted, ct);
                ValidateHistory(await HistoryAsync(client, First, ct), First, completed: true);
            }
            finally
            {
                await stopped.CancelAsync();
                await Assert.ThrowsAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(15)));
            }
        }

        // Worker is stopped. Temporal accepts and persists the signal without completing the execution.
        await second.SignalAsync(workflow => workflow.ReleaseAsync());
        var history = await HistoryAsync(client, Restart, ct);
        Assert.IsTrue(history.Events.Any(evt => evt.EventType == EventType.WorkflowExecutionSignaled));
        Assert.IsFalse(history.Events.Any(evt => evt.EventType == EventType.WorkflowExecutionCompleted));
        ValidateHistory(history, Restart, completed: false);
    }

    [TestMethod]
    [TestCategory("Integration")]
    [TestCategory("AfterRestart")]
    public async Task ActualServerAndDatabaseRestartPreserveIdOnlyWorkflow()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = timeout.Token;
        var client = await ConnectTestAsync(ct);
        var persisted = await HistoryAsync(client, Restart, ct);
        Assert.IsTrue(persisted.Events.Any(evt => evt.EventType == EventType.WorkflowExecutionSignaled));
        Assert.IsFalse(persisted.Events.Any(evt => evt.EventType == EventType.WorkflowExecutionCompleted));

        using var stopped = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var worker = LocalTemporal.CreateWorker(client);
        var running = worker.ExecuteAsync(stopped.Token);
        try
        {
            var handle = client.GetWorkflowHandle<FixtureWorkflow, Guid>(FixtureWorkflow.Id(Restart));
            Assert.AreEqual(Restart, await handle.GetResultAsync().WaitAsync(ct));
            ValidateHistory(await HistoryAsync(client, Restart, ct), Restart, completed: true);
        }
        finally
        {
            await stopped.CancelAsync();
            await Assert.ThrowsAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(15)));
        }
    }

    internal static async Task<TemporalClient> ConnectTestAsync(CancellationToken ct)
    {
        if (Environment.GetEnvironmentVariable("PRIVACYPIPE_TEMPORAL_TEST") != "1" ||
            Environment.GetEnvironmentVariable("PRIVACYPIPE_TEMPORAL_NAMESPACE") != "privacypipe-test")
            throw new InvalidOperationException("Run scripts/test-temporal.sh to provision the isolated fixture service.");
        return await LocalTemporal.FromEnvironment().ConnectAsync(ct);
    }

    private static Task<WorkflowHandle<FixtureWorkflow, Guid>> StartAsync(TemporalClient client, Guid id) =>
        client.StartWorkflowAsync((FixtureWorkflow workflow) => workflow.RunAsync(id), new WorkflowOptions(FixtureWorkflow.Id(id), WorkflowQueues.Standard)
        {
            ExecutionTimeout = TimeSpan.FromMinutes(15),
        });

    internal static async Task<History> HistoryAsync(TemporalClient client, Guid id, CancellationToken ct)
    {
        var result = await client.Connection.WorkflowService.GetWorkflowExecutionHistoryAsync(new GetWorkflowExecutionHistoryRequest
        {
            Namespace = "privacypipe-test",
            Execution = new Temporalio.Api.Common.V1.WorkflowExecution { WorkflowId = FixtureWorkflow.Id(id) },
        }, new RpcOptions { Timeout = TimeSpan.FromSeconds(5), CancellationToken = ct });
        Assert.AreEqual(ByteString.Empty, result.NextPageToken);
        return result.History;
    }

    private static async Task WaitForEventAsync(TemporalClient client, Guid id, EventType eventType, CancellationToken ct)
    {
        while (!(await HistoryAsync(client, id, ct)).Events.Any(evt => evt.EventType == eventType))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
        }
    }

    private static void ValidateHistory(History history, Guid expected, bool completed)
    {
        var started = history.Events.Single(evt => evt.EventType == EventType.WorkflowExecutionStarted).WorkflowExecutionStartedEventAttributes;
        StringAssert.StartsWith(started.Identity, "privacypipe-local-");
        Assert.IsTrue(started.Memo is null || started.Memo.Fields.Count == 0);
        Assert.IsTrue(started.SearchAttributes is null || started.SearchAttributes.IndexedFields.Count == 0);
        Assert.AreEqual(1, started.Input.Payloads_.Count);
        Assert.AreEqual(expected, System.Text.Json.JsonSerializer.Deserialize<Guid>(started.Input.Payloads_[0].Data.Span));
        foreach (var signaled in history.Events.Where(evt => evt.EventType == EventType.WorkflowExecutionSignaled))
        {
            Assert.IsTrue(signaled.WorkflowExecutionSignaledEventAttributes.Input is null ||
                signaled.WorkflowExecutionSignaledEventAttributes.Input.Payloads_.Count == 0);
        }
        Assert.IsFalse(history.Events.Any(evt => evt.EventType == EventType.ActivityTaskScheduled));
        if (completed)
        {
            var result = history.Events.Single(evt => evt.EventType == EventType.WorkflowExecutionCompleted).WorkflowExecutionCompletedEventAttributes.Result;
            Assert.AreEqual(1, result.Payloads_.Count);
            Assert.AreEqual(expected, System.Text.Json.JsonSerializer.Deserialize<Guid>(result.Payloads_[0].Data.Span));
        }
    }
}
