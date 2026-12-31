using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>One step in a board card's latest workflow run progress strip.</summary>
/// <param name="Id">The workflow graph node id (e.g. 'bugfix', 'review_2', 'wait_ci_1').</param>
/// <param name="Title">The human-readable step title (or node id when none).</param>
/// <param name="Status">'pending', 'running', 'waiting', 'succeeded', 'failed', 'skipped' or 'cancelled'.</param>
/// <param name="StartedAt">When the step started, or null while pending.</param>
/// <param name="EndedAt">When the step ended, or null while pending or in flight.</param>
/// <param name="Seconds">How long the step ran in seconds once ended, or null while pending or in flight.</param>
public sealed record BoardCardRunStep(
    NodeId Id,
    string Title,
    string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? StartedAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? EndedAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Seconds = null);
