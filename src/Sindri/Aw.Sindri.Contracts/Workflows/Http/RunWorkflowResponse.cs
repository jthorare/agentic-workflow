using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>What a manual trigger became.</summary>
/// <param name="Run">The run's id (for a skip, the id it would have had).</param>
/// <param name="Status">'started', 'queued' or 'skipped'.</param>
/// <param name="Reason">Why it was skipped or queued, or null when it started.</param>
public sealed record RunWorkflowResponse(WorkflowRunId Run, string Status, string? Reason)
{
    /// <summary>For a request with an id: the one node whose output is the run's result, or null when the revision ends in several and names none.</summary>
    public NodeId? ResultNode { get; init; }
    /// <summary>True when the request id already started this run, so nothing started now.</summary>
    public bool Again { get; init; }
}
