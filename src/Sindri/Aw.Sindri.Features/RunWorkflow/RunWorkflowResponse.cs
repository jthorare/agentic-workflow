using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.RunWorkflow;

/// <summary>What a manual trigger became.</summary>
/// <param name="Run">The run's id (for a skip, the id it would have had).</param>
/// <param name="Status">'started', 'queued' or 'skipped'.</param>
/// <param name="Reason">Why it was skipped or queued, or null when it started.</param>
internal sealed record RunWorkflowResponse(WorkflowRunId Run, string Status, string? Reason)
{
    /// <summary>For a request with an id: the one node whose output is the run's result, or null when the revision ends in several and names none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NodeId? ResultNode { get; init; }

    /// <summary>True when the request id already started this run, so nothing started now.</summary>
    [JsonIgnore]
    public bool Again { get; init; }
}
