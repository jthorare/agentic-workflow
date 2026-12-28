using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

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
    /// <summary>How the run says it ended, or null when it has no 'run_outcome' step that ran.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public RunOutcome? Outcome { get; init; }

    /// <summary>The redacted question when the run's live skill session is waiting on the owner, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WaitingQuestion { get; init; }

    /// <summary>True when the run waits on a person: an open question, or its session sits at its prompt, with or without words. A screen reads it from the card's status.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AsksOwner { get; init; }

    /// <summary>True while every step the run is at only waits on a clock or on a pull request, so nothing works. The card's status says Waiting; no screen reads it.</summary>
    [JsonIgnore]
    public bool Parked { get; init; }

    /// <summary>True for a failed run of a card in a finished column that started before the card got there; a failure Done itself started stays false.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool BeforeDone { get; init; }

    /// <summary>True for a run that did not do the work and started before the card came to the column it is in now.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MovedSince { get; init; }

    /// <summary>The lock the live session's test run is queued for, or null when nothing is queued.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardCardLockWait? LockWait { get; init; }

    /// <summary>What a step of the run waits for while the card's agent is in its way, or null when none waits.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardCardSeatWait? SeatWait { get; init; }

    /// <summary>The live workflow launch session ref ('&lt;agent&gt;/snd-&lt;launchId&gt;') when a launch runs in tmux, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LaunchSession { get; init; }

    /// <summary>The currently active (or stopped) workflow node id (e.g. 'bugfix', 'review_2', 'wait_ci_1'), or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NodeId? CurrentStepId { get; init; }

    /// <summary>The human-readable title of <see cref="CurrentStepId"/>, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CurrentStepTitle { get; init; }

    /// <summary>When the current active step started, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? CurrentStepStartedAt { get; init; }

    /// <summary>How many workflow steps have completed (succeeded or skipped), or null when step progress is unavailable.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? CompletedSteps { get; init; }

    /// <summary>Total number of steps in the workflow revision (or recorded node runs), or null when unavailable.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TotalSteps { get; init; }

    /// <summary>When the run's live agent session last showed heartbeat or hook activity, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? LastActivityAt { get; init; }

    /// <summary>Seconds of quiet after <see cref="LastActivityAt"/> before the UI flags the run as stale/potentially hung, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StaleAfterSeconds { get; init; }

    /// <summary>Ordered workflow steps (completed, active, pending) for the detail panel progress strip, or null when unavailable.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BoardCardRunStep>? Steps { get; init; }

    /// <summary>How Sindri is bringing the current step back after it lost its session (teams seam 4), or null when there is no recovery.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StepRecovery? Recovery { get; init; }
}
