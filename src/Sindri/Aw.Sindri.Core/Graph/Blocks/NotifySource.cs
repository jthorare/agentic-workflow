using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Which step posted a note.</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The node.</param>
/// <param name="Item">The loop item, from 1, when the node is in a 'for_each' body, else null: each item has its own row.</param>
public sealed record NotifySource(WorkflowRunId Run, NodeId Node, int? Item);
