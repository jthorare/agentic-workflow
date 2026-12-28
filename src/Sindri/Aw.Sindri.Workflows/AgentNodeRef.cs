using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>Which node run an agent-node activity works on (PR 7).</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The node.</param>
/// <param name="ItemIndex">The item's position inside a 'for_each', 0 for a node that runs once.</param>
/// <param name="Pivot">True for the one continuation on another agent.</param>
/// <param name="From">With <paramref name="Pivot"/>, the agent that ran first.</param>
/// <param name="After">With <paramref name="Pivot"/>, the launch being continued (it can be a timer follow-up): stopped before the continuation starts.</param>
internal sealed record AgentNodeRef(WorkflowRunId Run, NodeId Node, int ItemIndex, bool Pivot = false, string? From = null, string? After = null)
{
    /// <summary>Gets a value indicating whether a step without an agent takes the first of the agreed order (L21). False in a run that began before that: it keeps 'workflow.agent.target'.</summary>
    public bool Ordered { get; init; }
}
