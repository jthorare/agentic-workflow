using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Graphs;
using Temporalio.Common;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Scheduling;

/// <summary>How the graph workflows call their activities; <see cref="GraphWorkflow"/> and <see cref="GraphIterationWorkflow"/> share them.</summary>
internal static class GraphActivityOptions
{
    /// <summary>Retried without end, backing off to 30 seconds.</summary>
    public static RetryPolicy Unbounded { get; } = new()
    {
        InitialInterval = TimeSpan.FromMilliseconds(100),
        BackoffCoefficient = 2,
        MaximumInterval = TimeSpan.FromSeconds(30),
        MaximumAttempts = 0,
    };

    /// <summary>
    /// Ten attempts with the same backoff (about a minute in all). why: a store that stays broken (disk full, a locked database) must not keep a run 'running' for ever (issue 2999);
    /// after the last attempt the workflow ends the run 'failed' with the error text and the next run of the workflow gets its turn.
    /// </summary>
    public static RetryPolicy Bounded { get; } = new()
    {
        InitialInterval = TimeSpan.FromMilliseconds(100),
        BackoffCoefficient = 2,
        MaximumInterval = TimeSpan.FromSeconds(30),
        MaximumAttempts = 10,
    };

    // why: an attempt that meets a pause of the writes waits in it (issue 7057, PauseInterceptor) and beats while it waits; one that is silent for a minute is taken for dead, as before
    private static readonly TimeSpan _writeAttempt = TimeSpan.FromHours(1);

    private static readonly TimeSpan _silent = TimeSpan.FromMinutes(1);

    /// <summary>Store and ledger writes run again a few times, like RecordEvent, then fail the run. Waiting out a pause of the writes costs no attempt (<see cref="PauseInterceptor"/>).</summary>
    public static ActivityOptions Write { get; } = new() { StartToCloseTimeout = _writeAttempt, HeartbeatTimeout = _silent, RetryPolicy = Bounded };

    /// <summary>The same writes after a cancel must not be cancelled with the workflow.</summary>
    public static ActivityOptions Detached { get; } = new() { StartToCloseTimeout = _writeAttempt, HeartbeatTimeout = _silent, RetryPolicy = Bounded, CancellationToken = CancellationToken.None };

    /// <summary>One attempt, because a block may have side effects (notify); a failure is the node's failure. The one retry, for views that are behind, is inside the activity (<see cref="ViewsCatchUp"/>).</summary>
    public static ActivityOptions Block { get; } = new() { StartToCloseTimeout = TimeSpan.FromHours(1), RetryPolicy = new RetryPolicy { MaximumAttempts = 1 } };
}
