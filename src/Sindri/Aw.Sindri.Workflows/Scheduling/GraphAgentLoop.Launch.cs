using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Scheduling;

/// <summary>The launch of <see cref="GraphAgentLoop"/>: asks again while the session cap is full, and retries a launch that throws up to the run's cap.</summary>
internal sealed partial class GraphAgentLoop
{
    private static readonly TimeSpan _stallBackoff = TimeSpan.FromSeconds(2);

    internal Func<QuestionAsk, Task<bool>>? AskQuota { get; init; }

    internal int HistoryLimit { get; init; } = 40_000;
    internal int PivotCount { get; set; }
    internal TurnCheckpoint? PendingTurn { get; private set; }
    internal Action<AgentCheckpoint>? Restart { get; set; }

    private bool CanPivot(AgentWait wait, AgentNodeEnding ending, AgentNodeRef reference)
    {
        if (!ending.Continuable || wait.TakenOver || ending.Left <= TimeSpan.Zero)
        {
            return false;
        }

        // The original marker already shipped with one continuation. Older histories must still stop after it.
        // @removeAfter 2027-03-31: Histories before the first switch stop on a limit.
        if (!Workflow.Patched("multi-sub-turn-1"))
        {
            return false;
        }

        // @removeAfter 2027-03-31: Histories with only the first patch end after one continuation.
        return Workflow.Patched("multi-sub-turn-bounded-1")
            ? PivotCount < NodeRunAddress.MaxPivots
            : !reference.Pivot && !ending.Stalled;
    }

    internal void Restore(AgentCheckpoint state)
    {
        PivotCount = state.PivotCount;
        PendingTurn = state.Turn;
        _delivered.UnionWith(state.Delivered);
        _untyped.UnionWith(state.Untyped);
        foreach (var timer in state.Timers)
        {
            Timer(timer);
        }
    }

    // Only between sessions, after close and before the next launch. Leave space for launch retries and the final writes.
    private void CheckHistory(TurnCheckpoint turn)
    {
        if ((Workflow.ContinueAsNewSuggested || Workflow.CurrentHistoryLength >= HistoryLimit) && Workflow.AllHandlersFinished)
        {
            Restart?.Invoke(new AgentCheckpoint(turn, PivotCount, [.. _timers.Values], [.. _delivered], [.. _untyped]));
        }
    }

    // why: a full session cap makes the activity hand back after its slice, and the workflow asks again
    private async Task<AgentNodeLaunched> Launch(AgentNodeRef reference, NodeAgentRecorder events)
    {
        // @removeAfter 2027-03-31: Older launches use one activity with unlimited retries.
        var attempts = Workflow.Patched("agent-launch-attempts-1");   // why: histories from before this change keep the one unbounded retried call
        AgentNodeLaunched started;
        var asked = false;
        while (true)
        {
            started = attempts
                ? await LaunchOnce(reference).ConfigureAwait(true)
                : await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.LaunchAsync(reference), _agentLaunch).ConfigureAwait(true);
            Workflow.CancellationToken.ThrowIfCancellationRequested();   // why: the launch is not cancelled with the workflow (_agentLaunch); a cancel that came during it stops here, and the catch closes what it made
            if (!asked && await RetryQuota(reference, started).ConfigureAwait(true))
            {
                asked = true;
                continue;
            }

            if (!started.Launched.Waiting)
            {
                break;
            }

            await events.Record(NodeAgentStates.WaitingForSlot, started.Launched.WaitText ?? NodeAgentStates.SlotWait).ConfigureAwait(true);
        }

        if (started.TestOutput is null)
        {
            await events.Record(NodeAgentStates.Launching).ConfigureAwait(true);
        }

        return started;
    }

    private async Task<bool> RetryQuota(AgentNodeRef reference, AgentNodeLaunched started)
    {
        if (AskQuota is null || started.Launched.Failure is not { } refusal
            || !string.Equals(refusal.Code, Core.SindriErrors.QuotaCapReached.Code, StringComparison.Ordinal)
            // @removeAfter 2027-03-31: Older launches fail without asking the owner.
            || !Workflow.Patched("agent-quota-pause-1"))
        {
            return false;
        }

        var question = new QuestionAsk(reference.Run, reference.Node, refusal.Message + " Retry after the quota resets?",
            ["Retry", "Stop"], Default: null, TimeoutAt: null)
        {
            Item = reference.ItemIndex == 0 ? null : reference.ItemIndex,
            BatchWorkflow = reference.ItemIndex == 0 ? null : Workflow.Info.WorkflowId,
        };
        return await AskQuota(question).ConfigureAwait(true);
    }

    // One launch attempt per activity call, retried here: the launch is not cancelled with the workflow (it raced its own completion, #2469), so a launch that keeps throwing
    // is only stoppable between attempts. After each failure the workflow checks for a cancel, and the back-off timer ends on one.
    // After the cap the last error leaves, and RunAgent turns it into a failed node. The cap is the history's bound: each attempt adds a fixed number of events (the activity, its task and the back-off timer),
    // and Temporal ends a workflow at 51,200 events with no ledger record. ~1 h of attempts at the 30 s back-off is 120 attempts, plus the ramp from 100 ms (about 9 attempts in the first minute).
    internal const int DefaultAgentLaunchAttempts = 130;

    private async Task<AgentNodeLaunched> LaunchOnce(AgentNodeRef reference)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.LaunchAsync(reference), _agentLaunchAttempt).ConfigureAwait(true);
            }
            catch (ActivityFailureException)
            {
                // why: Patched runs only at the cap, so a history shorter than the cap gets no marker. A history that already went past the cap (a launch that failed for over an hour before this change) holds a back-off timer here, so on its replay Patched is false and it keeps retrying as before; failing the node there would not match that history (nondeterminism, #2578)
                // @removeAfter 2027-03-31: Preserve retries recorded before the launch cap.
                if (attempt + 1 >= _agentLaunchAttempts && Workflow.Patched("agent-launch-cap-1"))
                {
                    throw;
                }

                Workflow.CancellationToken.ThrowIfCancellationRequested();
                var backoff = TimeSpan.FromMilliseconds(Math.Min(30_000, 100 * Math.Pow(2, Math.Min(attempt, 10))));
                await Workflow.DelayAsync(backoff, Workflow.CancellationToken).ConfigureAwait(true);
            }
        }
    }
}
