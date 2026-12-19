using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>The 'pr_wait' park of a loop item (#5511 PR 1); the run's walk has its own in GraphWorkflow.Wait.cs.</summary>
internal sealed partial class GraphIterationWorkflow
{
    // why: a 'pr_wait' item sleeps between reads of its pull request, still running, so a cancel ends it 'cancelled'; every other node parks as before
    private Task<GraphBlockOutcome> ParkWithPr(GraphNode node, GraphBlockOutcome outcome) =>
        outcome.Status == NodeRunStatus.Succeeded && !outcome.Fenced && string.Equals(node.Type, PrWaitBlock.TypeName, StringComparison.Ordinal) && Workflow.Patched("graph-iteration-pr-wait")
            ? GraphWorkflow.PrWait(outcome, () => RunBlock(node, _item))
            : Park(node, outcome);
}
