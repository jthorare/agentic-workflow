using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>One step of a run: a node, and inside a loop one of its items.</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The node.</param>
/// <param name="Item">The loop item counted from 1, or 0 outside a loop.</param>
public sealed record RunStep(WorkflowRunId Run, NodeId Node, int Item);
