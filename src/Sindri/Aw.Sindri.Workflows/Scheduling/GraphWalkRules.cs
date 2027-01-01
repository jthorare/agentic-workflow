using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Scheduling;

/// <summary>The rules that decide which node runs next, shared by the run's walk and a batch's walk of one item.</summary>
internal static class GraphWalkRules
{
    /// <summary>Every edge into the node leaves a node that is already decided (ran or was skipped).</summary>
    /// <param name="spec">The spec.</param>
    /// <param name="node">The node.</param>
    /// <param name="decided">The nodes that ran or were skipped.</param>
    /// <returns>True when the node may be looked at.</returns>
    public static bool Ready(GraphSpec spec, GraphNode node, IReadOnlySet<NodeId> decided) => spec.Edges.Where(e => e.To == node.Id).All(e => decided.Contains(e.From));

    /// <summary>A node with no edge into it always runs; any other runs when some edge into it left by a branch its source took.</summary>
    /// <param name="spec">The spec.</param>
    /// <param name="node">The node.</param>
    /// <param name="taken">The branches each decided node took.</param>
    /// <returns>True when the node runs.</returns>
    public static bool Live(GraphSpec spec, GraphNode node, IReadOnlyDictionary<NodeId, IReadOnlyList<string>> taken)
    {
        var incoming = spec.Edges.Where(e => e.To == node.Id).ToList();
        return incoming.Count == 0 || incoming.Exists(e => taken.TryGetValue(e.From, out var branches) && branches.Contains(e.Output ?? "out", StringComparer.Ordinal));
    }

    /// <summary>A succeeded step that changed nothing leaves only by 'noChange'. A graph that goes on from the step but has no such edge would skip the rest and end succeeded, so the step fails instead.</summary>
    /// <param name="spec">The spec.</param>
    /// <param name="node">The node.</param>
    /// <param name="outcome">What the node answered.</param>
    /// <returns>The outcome, or the failure.</returns>
    public static GraphBlockOutcome Routed(GraphSpec spec, GraphNode node, GraphBlockOutcome outcome)
    {
        // why: a cut command must never count as a success: without a 'failed' edge the step fails, as it did before (issue 6979)
        if (CommandGateCut.Interrupted(node, outcome) && !spec.Edges.Any(e => e.From == node.Id && string.Equals(e.Output, "failed", StringComparison.Ordinal)))
        {
            return outcome with { Status = NodeRunStatus.Failed, Taken = [], Error = CommandGateCut.Reason };
        }

        if (outcome.Status != NodeRunStatus.Succeeded || outcome.Taken is not [RunSkillBlock.NoChangeOutcome])
        {
            return outcome;
        }

        var leaving = spec.Edges.Where(e => e.From == node.Id).ToList();
        // @removeAfter 2027-03-31: Preserve the edge taken by older no-change results.
        if (leaving.Count == 0 || leaving.Exists(static e => string.Equals(e.Output, RunSkillBlock.NoChangeOutcome, StringComparison.Ordinal)) || !Workflow.Patched("graph-nochange-edge"))
        {
            return outcome;
        }

        return outcome with { Status = NodeRunStatus.Failed, Taken = [], Error = "the step changed nothing and the graph has no 'noChange' edge from it, so every step after it would be skipped; add one (sindri wf edit)" };
    }
}
