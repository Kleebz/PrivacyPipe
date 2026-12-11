using System.Runtime.InteropServices;
using PrivacyPipe.Worker;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, args) =>
{
    args.Cancel = true;
    cancellation.Cancel();
};
using var signal = OperatingSystem.IsWindows() ? null : PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
{
    context.Cancel = true;
    cancellation.Cancel();
});

try
{
    if (args.Length != 0 && !(args.Length == 1 && args[0] is "--check" or "--status" or "--synthetic-test"))
        throw new InvalidOperationException("Unsupported worker argument.");

    var client = await LocalTemporal.FromEnvironment().ConnectAsync(cancellation.Token);
    if (args.Length == 0 || args[0] == "--synthetic-test")
    {
        using var worker = args.Length == 0 ? LocalTemporal.CreateWorker(client) :
            LocalTemporal.CreateSyntheticWorker(client, SyntheticActivities.ForIsolatedTests());
        Console.WriteLine("PrivacyPipe local standard worker starting.");
        await worker.ExecuteAsync(cancellation.Token);
    }
    else if (args[0] == "--status")
    {
        int? standard = await LocalTemporal.RecentPollersAsync(client, PrivacyPipe.Workflows.WorkflowQueues.Standard, cancellation.Token);
        int? synthetic = await LocalTemporal.RecentPollersAsync(client, PrivacyPipe.Workflows.SyntheticAttemptContract.Queue, cancellation.Token);
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { ServerHealthy = true, StandardRecentPollers = standard, SyntheticRecentPollers = synthetic }));
    }
    else
    {
        Console.WriteLine("Local Temporal health check passed.");
    }
}
catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
{
    // Normal service shutdown.
}
catch (Exception)
{
    Console.Error.WriteLine("PrivacyPipe worker startup or execution failed.");
    Environment.ExitCode = 1;
}
