namespace Aw.Sindri.Core.Boards;

/// <summary>A stored card as a board shows it.</summary>
/// <param name="Card">The card.</param>
/// <param name="Pr">Its PR's live state, or null when it is bound to none or the PR is no longer open.</param>
/// <param name="Worktrees">The tracked worktrees of the card or its PR.</param>
/// <param name="Sessions">The sessions linked to the card or its PR.</param>
public sealed record BoardCardView(BoardCardRow Card, BoardPrStatus? Pr, IReadOnlyList<string> Worktrees, IReadOnlyList<string> Sessions);
