using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Contracts.Boards;

/// <summary>Summary of the latest live workflow run bound to a stored board card.</summary>
/// <param name="RunId">The run id ('&lt;slug&gt;@&lt;revision&gt;:&lt;occurrence&gt;').</param>
/// <param name="Workflow">The workflow slug.</param>
/// <param name="Status">'queued', 'running', 'waiting', 'succeeded', 'failed' or 'cancelled'.</param>
/// <param name="Error">Why the run failed or was cancelled, or null.</param>
/// <param name="StartedAt">When the run started.</param>
/// <param name="EndedAt">When the run ended, or null while in flight.</param>
/// <param name="WaitingQuestion">The redacted question when the run's live skill session waits on the owner, or null.</param>
/// <param name="LaunchSession">The live workflow launch session ref ('&lt;agent&gt;/snd-&lt;launchId&gt;'), or null.</param>
/// <param name="CurrentStepId">The currently active (or stopped) workflow node id, or null.</param>
/// <param name="CurrentStepTitle">The human-readable title of <paramref name="CurrentStepId"/>, or null.</param>
/// <param name="CurrentStepStartedAt">When the active step started, or null.</param>
/// <param name="CompletedSteps">How many workflow steps have completed, or null.</param>
/// <param name="TotalSteps">Total number of workflow steps, or null.</param>
/// <param name="LastActivityAt">When the run's live agent session last reported activity/heartbeat, or null.</param>
/// <param name="StaleAfterSeconds">Seconds of quiet after <paramref name="LastActivityAt"/> before the chip flags the run stale, or null.</param>
/// <param name="Steps">Compact ordered workflow steps for the detail panel progress strip, or null.</param>
/// <param name="SeatWait">What a step of the run waits for while the card's agent is in its way, or null.</param>
/// <param name="LockWait">The lock the live session's test run is queued for, or null.</param>
/// <param name="BeforeDone">True for a failed run that started before its card was done.</param>
public sealed record BoardCardRunSummaryView(
    string RunId,
    string Workflow,
    string Status,
    string? Error = null,
    DateTimeOffset? StartedAt = null,
    DateTimeOffset? EndedAt = null,
    string? WaitingQuestion = null,
    string? LaunchSession = null,
    string? CurrentStepId = null,
    string? CurrentStepTitle = null,
    DateTimeOffset? CurrentStepStartedAt = null,
    int? CompletedSteps = null,
    int? TotalSteps = null,
    DateTimeOffset? LastActivityAt = null,
    int? StaleAfterSeconds = null,
    IReadOnlyList<BoardCardRunStepView>? Steps = null,
    BoardCardLockWaitView? LockWait = null,
    BoardCardSeatWaitView? SeatWait = null,
    bool BeforeDone = false)
{
    /// <summary>How the run says it ended, or null when it doesn't say or the Sindri is older than the field.</summary>
    public RunOutcomeView? Outcome { get; init; }

    /// <summary>True when the run did not do the work and the card has moved to another column since it started.</summary>
    public bool MovedSince { get; init; }

    /// <summary>The current step's recovery, or null when there is none or the Sindri is older than the field.</summary>
    public StepRecoveryView? Recovery { get; init; }
}
