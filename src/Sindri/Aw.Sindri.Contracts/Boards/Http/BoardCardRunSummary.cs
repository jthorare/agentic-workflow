using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Ids;
using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Boards.Http;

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
    public RunOutcome? Outcome { get; init; }
    public string? WaitingQuestion { get; init; }
    public bool AsksOwner { get; init; }
    public bool Parked { get; init; }
    public bool BeforeDone { get; init; }
    public bool MovedSince { get; init; }
    public BoardCardLockWait? LockWait { get; init; }
    public BoardCardSeatWait? SeatWait { get; init; }
    public string? LaunchSession { get; init; }
    public NodeId? CurrentStepId { get; init; }
    public string? CurrentStepTitle { get; init; }
    public DateTimeOffset? CurrentStepStartedAt { get; init; }
    public int? CompletedSteps { get; init; }
    public int? TotalSteps { get; init; }
    public DateTimeOffset? LastActivityAt { get; init; }
    public int? StaleAfterSeconds { get; init; }
    public IReadOnlyList<BoardCardRunStep>? Steps { get; init; }
    public StepRecovery? Recovery { get; init; }
}
