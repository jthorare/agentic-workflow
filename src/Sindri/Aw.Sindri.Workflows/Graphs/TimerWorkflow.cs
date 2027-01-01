using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Graphs;

/// <summary>One agent timer (issue 5555): sleeps until its time, then hands it on. It is its own workflow so it fires after the run ended too.</summary>
[Workflow("TimerWorkflow")]
internal sealed class TimerWorkflow
{
    [WorkflowRun]
#pragma warning disable CA1822 // why: Temporal calls a workflow's run method on an instance
    public async Task RunAsync(string timer, DateTimeOffset fireAt)
#pragma warning restore CA1822
    {
        var left = fireAt - new DateTimeOffset(Workflow.UtcNow);
        if (left > TimeSpan.Zero)
        {
            await Workflow.DelayAsync(left, Workflow.CancellationToken).ConfigureAwait(true);
        }

        await Workflow.ExecuteActivityAsync((AgentTimerActivities a) => a.FireAsync(timer), new ActivityOptions { StartToCloseTimeout = TimeSpan.FromMinutes(5), RetryPolicy = GraphActivityOptions.Unbounded }).ConfigureAwait(true);
    }
}
