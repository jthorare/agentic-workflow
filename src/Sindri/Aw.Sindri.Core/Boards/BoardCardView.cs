using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>A stored card as a board shows it.</summary>
/// <param name="Card">The card.</param>
/// <param name="Pr">Its PR's live state, or null when it is bound to none or the PR is no longer open.</param>
/// <param name="Worktrees">The tracked worktrees of the card or its PR.</param>
/// <param name="Sessions">The sessions linked to the card or its PR.</param>
public sealed record BoardCardView(BoardCardRow Card, BoardPrStatus? Pr, IReadOnlyList<string> Worktrees, IReadOnlyList<string> Sessions)
{
    /// <summary>Whether the card stands for the issue it shows, and is not merely about it; left out when not (issue 5983).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OfIssue { get; init; }

    /// <summary>The Home rows of the open decisions that wait on the owner for this card (issue 5251), joined at read time from the same view Home reads, so an answer takes one off both; left out when there is none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<HomeRowId>? Decisions { get; init; }

    /// <summary>When the oldest of <see cref="Decisions"/> began to wait; the card's status counts from it.</summary>
    [JsonIgnore]
    public DateTimeOffset? DecisionsSince { get; init; }

    /// <summary>The Rex blocks the card's live linked sessions run in (their aw:fleet REX_BLOCK), distinct and sorted; empty when none runs in Rex.</summary>
    public IReadOnlyList<string> RexBlocks { get; init; } = [];

    /// <summary>How many of <see cref="Sessions"/> the session collector sees running now; 0 when its data is old or missing.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int WorkingSessions { get; init; }

    /// <summary>The latest live workflow run bound to this card, joined read-side from the workflow-runs view; left out when there is none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardCardRunSummary? LatestRun { get; init; }

    /// <summary>Whether the card's PR merged, once it is no longer open: true when it merged, false when it was closed without a merge. Null, and left out, while it is open, when the card has none, and when no stored record says it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? PrMerged { get; init; }

    /// <summary>True when a workflow run of this card, ended or not, started an agent; left out when none is known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HadAgent { get; init; }

    /// <summary>True when the board read finds that the card's agent ended and can be resumed; the card's own read is the stronger one. Left out means unknown, never ended.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AgentEnded { get; init; }

    /// <summary>True beside <see cref="AgentEnded"/> when a person stopped that agent; left out when not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AgentStopped { get; init; }

    /// <summary>When a person stopped the agent; the card's status counts from it.</summary>
    [JsonIgnore]
    public DateTimeOffset? StoppedAt { get; init; }

    /// <summary>Why Resume would be refused for the ended agent, as the card's own read says it; left out when nothing refuses it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardSeatRefusal? ResumeRefusal { get; init; }

    /// <summary>The subtasks of the card's issue; left out when it has none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardSubtasks? Subtasks { get; init; }

    /// <summary>The key of the issue the card's issue is a subtask of; left out when it is none's.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PartOf { get; init; }

    /// <summary>The card's status line (seam A); null, and left out, when none was made.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardStatus? Status { get; init; }

    /// <summary>The card's own merge permission (seam B); null, and left out, until W11 stores it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardMergeRule? Merge { get; init; }
}
