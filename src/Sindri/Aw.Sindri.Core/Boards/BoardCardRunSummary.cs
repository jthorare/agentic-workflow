using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>Summary of the latest workflow run bound to or linked to a board card.</summary>
/// <param name="RunId">The run id ('&lt;slug&gt;@&lt;revision&gt;:&lt;occurrence&gt;').</param>
/// <param name="Workflow">The workflow slug.</param>
/// <param name="Status">'queued', 'running', 'waiting', 'succeeded', 'failed' or 'cancelled'.</param>
/// <param name="Error">Why the run failed (or was cancelled), or null.</param>
/// <param name="StartedAt">When the run started.</param>
/// <param name="EndedAt">When the run ended, or null while running.</param>
public sealed record BoardCardRunSummary(
    WorkflowRunId RunId,
    string Workflow,
    string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Error = null,
    DateTimeOffset StartedAt = default,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? EndedAt = null)
{
    /// <summary>The redacted question when the run's live skill session is waiting on the owner, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WaitingQuestion { get; init; }

    /// <summary>The live workflow launch session ref ('&lt;agent&gt;/snd-&lt;launchId&gt;') when a launch runs in tmux, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LaunchSession { get; init; }
}
