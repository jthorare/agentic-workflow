namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A stored card as a board shows it.</summary>
/// <param name="Card">The card.</param>
/// <param name="Pr">Its PR's live state, or null when it is bound to none or the PR is no longer open.</param>
/// <param name="Worktrees">The tracked worktrees of the card or its PR.</param>
/// <param name="Sessions">The sessions linked to the card or its PR.</param>
public sealed record BoardCardView(BoardCardRow Card, BoardPrStatus? Pr, IReadOnlyList<string> Worktrees, IReadOnlyList<string> Sessions)
{
    public bool OfIssue { get; init; }
    public IReadOnlyList<string>? Decisions { get; init; }
    public DateTimeOffset? DecisionsSince { get; init; }
    public IReadOnlyList<string> RexBlocks { get; init; } = [];
    public int WorkingSessions { get; init; }
    public BoardCardRunSummary? LatestRun { get; init; }
    public bool? PrMerged { get; init; }
    public bool HadAgent { get; init; }
    public bool AgentEnded { get; init; }
    public CardSeatRefusal? ResumeRefusal { get; init; }
    public BoardSubtasks? Subtasks { get; init; }
    public string? PartOf { get; init; }
    public CardStatus? Status { get; init; }
    public CardMergeRule? Merge { get; init; }
}
