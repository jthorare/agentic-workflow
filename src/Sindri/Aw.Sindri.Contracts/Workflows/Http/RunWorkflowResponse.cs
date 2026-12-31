using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>What a manual trigger became.</summary>
/// <param name="Run">The run's id (for a skip, the id it would have had).</param>
/// <param name="Status">'started', 'queued' or 'skipped'.</param>
/// <param name="Reason">Why it was skipped or queued, or null when it started.</param>
public sealed record RunWorkflowResponse(WorkflowRunId Run, string Status, string? Reason)
{
    public NodeId? ResultNode { get; init; }
    public bool Again { get; init; }
}
