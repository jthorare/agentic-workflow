using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.WaitForWorkflowRun;

/// <summary>Wait until a run asks something or ends (GET /sindri/workflow-runs/{run}/wait, 'sindri wf wait', MCP workflow_wait; issue 6379).</summary>
/// <param name="Run">The run.</param>
/// <param name="TimeoutSeconds">How long to wait, 1 to <see cref="MaxTimeoutSeconds"/>, or null for <see cref="DefaultTimeoutSeconds"/>.</param>
/// <param name="After">The highest question version the caller already saw, or null: only a newer question ends the wait.</param>
internal sealed record WaitForWorkflowRunRequest(WorkflowRunId Run, int? TimeoutSeconds = null, long? After = null) : IQuery<WaitForWorkflowRunResponse>
{
    /// <summary>The wait when the caller names none.</summary>
    internal const int DefaultTimeoutSeconds = 300;

    /// <summary>The longest wait of one call.</summary>
    internal const int MaxTimeoutSeconds = 600;
}
