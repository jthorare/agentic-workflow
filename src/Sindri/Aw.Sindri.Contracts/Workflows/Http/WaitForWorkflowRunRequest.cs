using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>Wait until a run asks something or ends (GET /sindri/workflow-runs/{run}/wait, 'sindri wf wait', MCP workflow_wait; issue 6379).</summary>
/// <param name="Run">The run.</param>
/// <param name="TimeoutSeconds">How long to wait, 1 to <c>MaxTimeoutSeconds</c>, or null for <c>DefaultTimeoutSeconds</c>.</param>
/// <param name="After">The highest question version the caller already saw, or null: only a newer question ends the wait.</param>
public sealed record WaitForWorkflowRunRequest(WorkflowRunId Run, int? TimeoutSeconds = null, long? After = null);
