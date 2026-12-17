using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// A card on a board (views.db 0018 'view_board_cards'), keyed by its id, folded from the 'board.card.*' events. A card bound to a PR (<paramref name="PrimaryPr"/>) gets the PR's live
/// review, CI and conflict state read-side (OpenPrBoardComposer); an open PR no card is bound to shows as a PR-only card that is never stored here.
/// </summary>
/// <param name="Id">The card's id.</param>
/// <param name="Board">The board it sits on.</param>
/// <param name="Column">Its column.</param>
/// <param name="Title">Its title.</param>
/// <param name="IssueKey">The tracker issue it stands for (a Linear key), or null.</param>
/// <param name="PrimaryPr">The PR it is bound to, as <see cref="BoardPr"/> writes it ('owner/name#42'), or null.</param>
/// <param name="HandsOff">Whether the owner took the card out of automation.</param>
/// <param name="Version">The card's version: 1 when added, one more on each change.</param>
/// <param name="UpdatedAt">When it last changed.</param>
public sealed record BoardCardRow(BoardCardId Id, BoardId Board, string Column, string Title, string? IssueKey, string? PrimaryPr, bool HandsOff, long Version, DateTimeOffset UpdatedAt);
