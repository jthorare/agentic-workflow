using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows;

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

            if (string.Equals(node.Type, PrWaitBlock.TypeName, StringComparison.Ordinal) && Workflow.Patched("graph-iteration-pr-wait"))
            {
                return GraphWorkflow.PrWait(outcome, () => RunBlock(node, _item));
            }
        }

        return Park(node, outcome);
    }
}
