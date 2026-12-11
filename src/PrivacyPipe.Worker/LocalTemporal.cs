using PrivacyPipe.Workflows;
using Temporalio.Api.Enums.V1;
using Temporalio.Api.TaskQueue.V1;
using Temporalio.Api.WorkflowService.V1;
using Temporalio.Client;
using Temporalio.Converters;
using Temporalio.Worker;

namespace PrivacyPipe.Worker;

/// <summary>Local authenticated worker connection; no externally supplied host or TLS bypass.</summary>
public sealed class LocalTemporal
{
    private readonly TemporalClientConnectOptions options;

    private LocalTemporal(TemporalClientConnectOptions options) => this.options = options;

    public static LocalTemporal FromEnvironment() => Load(
        Environment.GetEnvironmentVariable("PRIVACYPIPE_TEMPORAL_PORT"),
        Environment.GetEnvironmentVariable("PRIVACYPIPE_TEMPORAL_NAMESPACE"),
        Environment.GetEnvironmentVariable("PRIVACYPIPE_TEMPORAL_SECRET_DIR"));

    public static LocalTemporal Load(string? port, string? namespaceName, string? secretDir)
    {
        port ??= "7233";
        namespaceName ??= "privacypipe-local";
        if (!int.TryParse(port, out int parsedPort) || parsedPort is < 1 or > 65535 ||
            namespaceName is not ("privacypipe-local" or "privacypipe-test") ||
            string.IsNullOrWhiteSpace(secretDir) || !Path.IsPathFullyQualified(secretDir))
        {
            throw new InvalidOperationException("Invalid local Temporal configuration.");
        }

        return new(new TemporalClientConnectOptions($"127.0.0.1:{parsedPort}")
        {
            Namespace = namespaceName,
            Identity = $"privacypipe-local-{Guid.NewGuid():N}",
            DataConverter = DataConverter.Default with { FailureConverter = new RedactedFailureConverter() },
            // This fixed name matches the local certificate, regardless of the forwarded loopback port.
            Tls = new TlsOptions
            {
                Domain = "temporal",
                ServerRootCACert = ReadCertificate(secretDir, "ca.pem"),
                ClientCert = ReadCertificate(secretDir, "client.pem"),
                ClientPrivateKey = ReadCertificate(secretDir, "client.key"),
            },
        });
    }

    private static byte[] ReadCertificate(string dir, string name)
    {
        try
        {
            using var stream = File.OpenRead(Path.Combine(dir, name));
            if (stream.Length is < 1 or > 65_536)
                throw new InvalidOperationException("Invalid local Temporal credential.");
            byte[] bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            return bytes;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("Missing or unreadable local Temporal credential.");
        }
    }

    public async Task<TemporalClient> ConnectAsync(CancellationToken ct)
    {
        var client = await TemporalClient.ConnectAsync(options).WaitAsync(TimeSpan.FromSeconds(15), ct);
        if (!await client.Connection.CheckHealthAsync(options: new RpcOptions
        {
            Timeout = TimeSpan.FromSeconds(5),
            CancellationToken = ct,
        }))
        {
            throw new InvalidOperationException("Local Temporal service unavailable.");
        }

        return client;
    }

    public static async Task<int?> RecentPollersAsync(TemporalClient client, string queue, CancellationToken ct)
    {
        if (queue != WorkflowQueues.Standard && queue != SyntheticAttemptContract.Queue)
            throw new ArgumentException("Unknown local queue.");
        try
        {
            var response = await client.Connection.WorkflowService.DescribeTaskQueueAsync(new DescribeTaskQueueRequest
            {
                Namespace = client.Options.Namespace,
                TaskQueue = new TaskQueue { Name = queue, Kind = TaskQueueKind.Normal },
                TaskQueueType = TaskQueueType.Workflow,
            }, new RpcOptions { Timeout = TimeSpan.FromSeconds(5), CancellationToken = ct });
            // Temporal describes recently seen pollers; counts are not proof a worker is currently alive.
            return response.Pollers.Count;
        }
        catch (Temporalio.Exceptions.RpcException error) when (!ct.IsCancellationRequested)
        {
            // A queue query can fail independently of server health; never invent a zero count.
            Console.Error.WriteLine($"Local queue observation unavailable ({error.Code}).");
            return null;
        }
    }

    public static TemporalWorker CreateWorker(TemporalClient client) =>
        new(client, new TemporalWorkerOptions(WorkflowQueues.Standard)
        {
            MaxConcurrentWorkflowTasks = 4,
            MaxConcurrentActivities = 4,
            GracefulShutdownTimeout = TimeSpan.FromSeconds(10),
        }.AddWorkflow<FixtureWorkflow>());

    public static TemporalWorker CreateSyntheticWorker(TemporalClient client, SyntheticActivities activities) =>
        new(client, new TemporalWorkerOptions(SyntheticAttemptContract.Queue)
        {
            MaxConcurrentWorkflowTasks = 4,
            MaxConcurrentActivities = 4,
            GracefulShutdownTimeout = TimeSpan.FromSeconds(10),
        }.AddWorkflow<SyntheticAttemptWorkflow>().AddAllActivities(activities));
}
