using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Timers;

/// <summary>The node run a command receipt belongs to.</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The node.</param>
/// <param name="ItemIndex">The item's position, 0 outside a loop.</param>
public sealed record CommandStep(WorkflowRunId Run, NodeId Node, int ItemIndex);
