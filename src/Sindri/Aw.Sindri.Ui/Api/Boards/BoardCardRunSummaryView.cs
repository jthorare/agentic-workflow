namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>Summary of the latest live workflow run bound to a stored board card.</summary>
/// <param name="RunId">The run id ('&lt;slug&gt;@&lt;revision&gt;:&lt;occurrence&gt;').</param>
/// <param name="Workflow">The workflow slug.</param>
/// <param name="Status">'queued', 'running', 'waiting', 'succeeded', 'failed' or 'cancelled'.</param>
/// <param name="Error">Why the run failed or was cancelled, or null.</param>
/// <param name="StartedAt">When the run started.</param>
/// <param name="EndedAt">When the run ended, or null while in flight.</param>
/// <param name="WaitingQuestion">The redacted question when the run's live skill session waits on the owner, or null.</param>
/// <param name="LaunchSession">The live workflow launch session ref ('&lt;agent&gt;/snd-&lt;launchId&gt;'), or null.</param>
internal sealed record BoardCardRunSummaryView(
    string RunId,
    string Workflow,
    string Status,
    string? Error = null,
    DateTimeOffset? StartedAt = null,
    DateTimeOffset? EndedAt = null,
    string? WaitingQuestion = null,
    string? LaunchSession = null);
