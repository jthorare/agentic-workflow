using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>Which node execution the block activity is running, so the command port can name its receipt (issue 5555). Flows with the async call; null outside a block.</summary>
internal static class CommandReceiptScope
{
    private static readonly AsyncLocal<NodeRunAddress?> _current = new();

    public static NodeRunAddress? Current => _current.Value;

    public static void Enter(WorkflowRunId run, NodeId node, int itemIndex) => _current.Value = NodeRunAddress.Of(run, node, itemIndex);
}
