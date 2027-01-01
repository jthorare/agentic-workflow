using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Graphs;

/// <summary>The 'pr_wait' (#5511 PR 1) and 'board_card_wake' (issue 5979) parks of a loop item; the run's walk has its own in GraphWorkflow.Wait.cs.</summary>
internal sealed partial class GraphIterationWorkflow
{
    // why: such an item sleeps between two runs of its block, still running, so a cancel ends it 'cancelled'; every other node parks as before
    private Task<GraphBlockOutcome> ParkWithPr(GraphNode node, GraphBlockOutcome outcome)
    {
        if (outcome.Status == NodeRunStatus.Succeeded && !outcome.Fenced)
        {
            if (string.Equals(node.Type, BoardCardWakeBlock.TypeName, StringComparison.Ordinal))
            {
                return GraphWorkflow.CardWake(outcome, () => RunBlock(node, _item));
            }

            // @removeAfter 2027-03-31: Older iterations omit the PR poll.
            if (string.Equals(node.Type, PrWaitBlock.TypeName, StringComparison.Ordinal) && Workflow.Patched("graph-iteration-pr-wait"))
            {
                return GraphWorkflow.PrWait(outcome, () => RunBlock(node, _item));
            }
        }

        return Park(node, outcome);
    }

    private async Task<GraphBlockOutcome> RunBlock(GraphNode node, int item)
    {
        try
        {
            // why: a session outlives a plain activity and a person may take it over, so a run_agent or run_skill node runs the agent loop in the workflow, one session per item (#2470, #4915)
            var first = await Agents.RunSession(node, item, () => Workflow.ExecuteActivityAsync((GraphBlockActivities a) => a.RunBlockAsync(_run, node.Id, item), _block)).ConfigureAwait(true);
            return await RunWorkflowWait.After(node, first, () => WaitPass(node, item)).ConfigureAwait(true);
        }
        catch (ActivityFailureException e) when (RunWorkflowWait.CutFirst(node, item, e))
        {
            // why: a restart costs no pass and no cut, a time limit costs one cut
            var first = RunWorkflowWait.Stopped(e) ? await WaitPass(node, item).ConfigureAwait(true) : null;
            return await RunWorkflowWait.Passes(first, () => WaitPass(node, item)).ConfigureAwait(true);
        }
        catch (ActivityFailureException e) when (CommandGateCut.Applies(node, item, e))
        {
            return CommandGateCut.Outcome();
        }
        catch (ActivityFailureException e) when (!TemporalException.IsCanceledException(e))
        {
            return new GraphBlockOutcome(NodeRunStatus.Failed, Input: null, Output: null, [], e.InnerException?.Message ?? e.Message);
        }
    }

    // one more pass of a long 'run_workflow' wait; null when it was cut
    private async Task<GraphBlockOutcome?> WaitPass(GraphNode node, int item)
    {
        try
        {
            return await Workflow.ExecuteActivityAsync((GraphBlockActivities a) => a.RunBlockAsync(_run, node.Id, item), _block).ConfigureAwait(true);
        }
        catch (ActivityFailureException e) when (RunWorkflowWait.Cut(e))
        {
            return null;
        }
        catch (ActivityFailureException e) when (RunWorkflowWait.RunAgain(node, item, e))
        {
            return await WaitPass(node, item).ConfigureAwait(true);   // why: a restart costs no pass and no cut
        }
        catch (ActivityFailureException e) when (!TemporalException.IsCanceledException(e))
        {
            return new GraphBlockOutcome(NodeRunStatus.Failed, Input: null, Output: null, [], e.InnerException?.Message ?? e.Message);
        }
    }
}
