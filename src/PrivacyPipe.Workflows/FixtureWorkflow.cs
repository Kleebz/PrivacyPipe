using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace PrivacyPipe.Workflows;

public static class WorkflowQueues
{
    public const string Standard = "privacypipe-standard-v1";
}

/// <summary>Inert ID-only probe. No database, network, profile access or activities.</summary>
[Workflow("PrivacyPipeFixtureV1")]
public sealed class FixtureWorkflow
{
    private bool released;

    [WorkflowRun]
    public async Task<Guid> RunAsync(Guid fixtureId)
    {
        if (fixtureId == Guid.Empty)
        {
            throw new ApplicationFailureException("Opaque fixture ID required.", nonRetryable: true);
        }

        await Workflow.WaitConditionAsync(() => released);
        return fixtureId;
    }

    [WorkflowSignal]
    public Task ReleaseAsync()
    {
        released = true;
        return Task.CompletedTask;
    }

    public static string Id(Guid fixtureId) => $"fixture-{fixtureId:N}";
}
