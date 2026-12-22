using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>One agent timer (issue 5555): sleeps until its time, then hands it on. It is its own workflow so it fires after the run ended too.</summary>
[Workflow("TimerWorkflow")]
internal sealed class TimerWorkflow
{
    [WorkflowRun]
    public async Task RunAsync(string timer, DateTimeOffset fireAt)
    {
        var left = fireAt - new DateTimeOffset(Workflow.UtcNow);
        if (left > TimeSpan.Zero)
        {
            await Workflow.DelayAsync(left, Workflow.CancellationToken).ConfigureAwait(true);
        }

        await Workflow.ExecuteActivityAsync((AgentTimerActivities a) => a.FireAsync(timer), new ActivityOptions { StartToCloseTimeout = TimeSpan.FromMinutes(5), RetryPolicy = GraphActivityOptions.Unbounded }).ConfigureAwait(true);
    }
}
