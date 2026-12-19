namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>Summary of the latest live workflow run bound to a stored board card.</summary>
/// <param name="RunId">The run id ('&lt;slug&gt;@&lt;revision&gt;:&lt;occurrence&gt;').</param>
/// <param name="Workflow">The workflow slug.</param>
/// <param name="Status">'queued', 'running', 'waiting', 'succeeded', 'failed' or 'cancelled'.</param>
/// <param name="Error">Why the run failed or was cancelled, or null.</param>
/// <param name="StartedAt">When the run started.</param>
/// <param name="EndedAt">When the run ended, or null while in flight.</param>
internal sealed record BoardCardRunSummaryView(
    string RunId,
    string Workflow,
    string Status,
    string? Error = null,
    DateTimeOffset? StartedAt = null,
    DateTimeOffset? EndedAt = null);
