using System.Text.Json.Nodes;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>One run with what each of its nodes did.</summary>
/// <param name="Id">The run.</param>
/// <param name="Slug">The workflow.</param>
/// <param name="Revision">The revision it walked.</param>
/// <param name="Status">'queued', 'running', 'waiting', 'succeeded', 'failed' or 'cancelled'.</param>
/// <param name="Trigger">What started it, as the stored JSON object ('kind', and the payload or the tick).</param>
/// <param name="Outputs">Its outputs, or null while none.</param>
/// <param name="Error">Why it failed, or null.</param>
/// <param name="ItemId">The item it works for, or null.</param>
/// <param name="StartedAt">When it was recorded.</param>
/// <param name="EndedAt">When it ended, or null while it has not.</param>
/// <param name="Nodes">The node runs, by node id then item index.</param>
/// <param name="Tokens">The tokens the run used and its budget (#3805).</param>
public sealed record GetWorkflowRunResponse(
    WorkflowRunId Id,
    WorkflowSlug Slug,
    int Revision,
    string Status,
    JsonNode? Trigger,
    JsonNode? Outputs,
    string? Error,
    ItemId? ItemId,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    IReadOnlyList<NodeRunView> Nodes,
    RunTokens Tokens)
{
    public string TriggerKind { get; init; } = "";
    public string? Subject { get; init; }
    public string Mode { get; init; } = WorkflowRunMode.Live;
    public RunOutcome? Outcome { get; init; }

    /// <inheritdoc />
    public override string ToString() => "GetWorkflowRunResponse(hidden)";
}
