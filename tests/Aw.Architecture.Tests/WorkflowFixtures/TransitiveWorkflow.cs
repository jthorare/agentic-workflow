using Temporalio.Workflows;

namespace Aw.Architecture.Tests.WorkflowFixtures;

/// <summary>A workflow that makes no banned call itself: each one is behind a helper that is not nested in it (an ARCH-WF-001 fixture read as IL, never run).</summary>
[Workflow]
internal sealed class TransitiveWorkflow
{
    [WorkflowRun]
#pragma warning disable CA1822 // why: Temporal calls a workflow's run method on an instance
    public async Task RunAsync()
#pragma warning restore CA1822
    {
        await TransitiveHelper.StepAsync(CancellationToken.None).ConfigureAwait(true);
        await TransitiveHelper.Later(CancellationToken.None)().ConfigureAwait(true);
        await Through(new TransitiveWait()).ConfigureAwait(true);
        _ = await Workflow.ExecuteActivityAsync((TransitiveHelper h) => h.RecordAsync(TransitiveHelper.Argument()), new ActivityOptions { StartToCloseTimeout = TimeSpan.FromSeconds(1) }).ConfigureAwait(true);
    }

#pragma warning disable CA1859 // why: the call has to name the interface; the rule must find the implementation itself
    private static Task Through(ITransitiveWait wait) => wait.PauseAsync(CancellationToken.None);
#pragma warning restore CA1859
}
