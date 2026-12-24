using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What a 'linear_move_state' node asks <see cref="ILinearStatePort"/> to do. It names no issue: the issue is the one of the card the run is bound to.</summary>
/// <param name="Run">The run whose node asks.</param>
/// <param name="Node">The node.</param>
/// <param name="Item">The item's position inside a 'for_each' body (counted from 1), 0 for a node outside a loop.</param>
/// <param name="State">The name of the state to move the issue to, such as 'In Review'.</param>
public sealed record LinearStateMove(WorkflowRunId Run, NodeId Node, int Item, string State);
