using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The cancel was delivered to the run; it ends as 'cancelled' when its workflow stops.</summary>
/// <param name="Run">The run.</param>
public sealed record CancelWorkflowRunResponse(WorkflowRunId Run);
