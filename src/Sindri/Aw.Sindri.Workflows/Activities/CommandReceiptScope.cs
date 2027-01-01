using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>Which node execution the block activity is running, so the command port can name its receipt (issue 5555). Flows with the async call; null outside a block.</summary>
internal static class CommandReceiptScope
{
    private static readonly AsyncLocal<Execution?> _current = new();

    public static Execution? Current => _current.Value;

    public static void Enter(WorkflowRunId run, NodeId node, int itemIndex) => _current.Value = new Execution(run, node, itemIndex);

    internal sealed record Execution(WorkflowRunId Run, NodeId Node, int ItemIndex);
}
