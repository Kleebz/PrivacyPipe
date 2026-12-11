using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Cases;
using Temporalio.Api.Enums.V1;
using Temporalio.Client;
using Temporalio.Common;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace PrivacyPipe.Workflows;

public static class SyntheticAttemptContract
{
    public const string Queue = "privacypipe-synthetic-attempt-v1";
    public const string TickActivity = "PrivacyPipeSyntheticTickV1";
    public const string CancelActivity = "PrivacyPipeSyntheticCancelV1";
    public static string Id(AttemptId attempt) => $"synthetic-attempt-{attempt.Value:N}";
}

/// <summary>Only opaque ID, wake signals, timestamps and typed simulation statuses enter history.</summary>
[Workflow("PrivacyPipeSyntheticAttemptV1")]
public sealed class SyntheticAttemptWorkflow
{
    private long wakes;

    [WorkflowRun]
    public async Task<SyntheticProgress> RunAsync(Guid attemptId)
    {
        if (attemptId == Guid.Empty)
            throw new ApplicationFailureException("Opaque attempt ID required.", nonRetryable: true);

        try
        {
            while (true)
            {
                // Capture before the activity, so a signal between its read and the wait cannot be lost.
                long observed = wakes;
                var result = await Workflow.ExecuteActivityAsync<SyntheticProgress>(
                    SyntheticAttemptContract.TickActivity, [attemptId], Options());
                if (result.Finished) return result;
                var delay = TimeSpan.FromDays(1); // Periodic local recheck also recovers lost wake notifications.
                if (result.DueAt is { } due)
                    delay = TimeSpan.FromTicks(Math.Clamp((due - Workflow.UtcNow).Ticks, TimeSpan.FromSeconds(1).Ticks, delay.Ticks));
                await Workflow.WaitConditionAsync(() => wakes != observed, delay);
            }
        }
        catch (Exception) when (Workflow.CancellationToken.IsCancellationRequested)
        {
            var options = Options();
            options.CancellationToken = CancellationToken.None;
            await Workflow.ExecuteActivityAsync<SyntheticProgress>(SyntheticAttemptContract.CancelActivity, [attemptId], options);
            throw;
        }
    }

    [WorkflowSignal]
    public Task WakeAsync()
    {
        wakes++;
        return Task.CompletedTask;
    }

    private static ActivityOptions Options() => new()
    {
        StartToCloseTimeout = TimeSpan.FromMinutes(1),
        RetryPolicy = new RetryPolicy
        {
            MaximumAttempts = 3,
            InitialInterval = TimeSpan.FromSeconds(1),
            MaximumInterval = TimeSpan.FromSeconds(10)
        },
    };
}

public sealed class SyntheticWorkflowClient(ITemporalClient client)
{
    // Caller persists and validates the synthetic plan before starting. Repeating after a lost start
    // acknowledgement resolves to the same execution, including closed ones.
    public async Task<WorkflowHandle<SyntheticAttemptWorkflow, SyntheticProgress>> EnsureStartedAsync(AttemptId attempt)
    {
        if (attempt.Value == Guid.Empty) throw new ArgumentException("Opaque attempt ID required.");
        string id = SyntheticAttemptContract.Id(attempt);
        try
        {
            return await client.StartWorkflowAsync((SyntheticAttemptWorkflow workflow) => workflow.RunAsync(attempt.Value),
                new WorkflowOptions(id, SyntheticAttemptContract.Queue)
                {
                    IdReusePolicy = WorkflowIdReusePolicy.RejectDuplicate,
                });
        }
        catch (WorkflowAlreadyStartedException)
        {
            return client.GetWorkflowHandle<SyntheticAttemptWorkflow, SyntheticProgress>(id);
        }
    }

    // Wake is only a hint. Persist the scoped event first; an offline worker/timer recovers missed signals.
    public Task WakeAsync(AttemptId attempt) =>
        client.GetWorkflowHandle<SyntheticAttemptWorkflow>(SyntheticAttemptContract.Id(attempt))
            .SignalAsync(workflow => workflow.WakeAsync());
}
