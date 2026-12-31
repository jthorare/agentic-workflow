namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>An open PR no card is bound to, shown on a board in <c>Column</c>.</summary>
/// <param name="Pr">The PR's live state.</param>
/// <param name="Column">"In Review", or "Drafts" for a draft.</param>
/// <param name="Worktrees">The tracked worktrees bound to the PR.</param>
/// <param name="Sessions">The sessions linked to the PR.</param>
public sealed record BoardPrOnlyCard(BoardPrStatus Pr, string Column, IReadOnlyList<string> Worktrees, IReadOnlyList<string> Sessions)
{
    public IReadOnlyList<string> RexBlocks { get; init; } = [];
    public int WorkingSessions { get; init; }
    public CardStatus? Status { get; init; }
}
