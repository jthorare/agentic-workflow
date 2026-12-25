using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.GetWorkflowRun;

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
internal sealed record GetWorkflowRunResponse(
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
    /// <summary>The trigger kind: 'manual', 'schedule', 'cli' or 'agent' (same words as the run list). Issue 3683.</summary>
    public string TriggerKind { get; init; } = "";

    /// <summary>The key and title of the card the run is about, or null (issue 6443).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Subject { get; init; }

    /// <summary>'live' or 'test' (<see cref="WorkflowRunMode"/>): a test run's steps record "would have" rows and nothing real happened (Workflows page spec §3.2).</summary>
    public string Mode { get; init; } = WorkflowRunMode.Live;

    /// <summary>How the run says it ended (its last 'run_outcome' step that ran), or null without one. The status is unchanged by it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public RunOutcome? Outcome { get; init; }
}
