using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>
/// A card on a board (views.db 0018 'view_board_cards'), keyed by its id, folded from the 'board.card.*' events. A card bound to a PR (<paramref name="PrimaryPr"/>) gets the PR's live
/// review, CI and conflict state read-side (OpenPrBoardComposer); an open PR no card is bound to shows as a PR-only card that is never stored here.
/// </summary>
/// <param name="Id">The card's id.</param>
/// <param name="Board">The board it sits on.</param>
/// <param name="Column">Its column.</param>
/// <param name="Title">Its title.</param>
/// <param name="IssueKey">The tracker issue it stands for (a Linear key), or null.</param>
/// <param name="PrimaryPr">The PR it is bound to, as <c>BoardPr</c> writes it ('owner/name#42'), or null.</param>
/// <param name="HandsOff">Whether the owner took the card out of automation.</param>
/// <param name="Version">The card's version: 1 when added, one more on each move, hands-off change, primary PR change and reopen; a title or key edit and a link keep it.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="Source">What the card stands for, the identity its id is derived from (issue 5247); null for a card recorded before sources.</param>
/// <param name="Conflicts">The links the card asked for and another card holds (SND-CARD-001), oldest first; null or empty when there are none.</param>
/// <param name="Reopened">Why the card was last reopened, or null when it never was.</param>
public sealed record BoardCardRow(
    BoardCardId Id, BoardId Board, string Column, string Title, string? IssueKey, string? PrimaryPr, bool HandsOff, long Version, DateTimeOffset UpdatedAt,
    BoardCardSource? Source = null, IReadOnlyList<BoardCardConflict>? Conflicts = null, BoardCardReopen? Reopened = null)
{
    public bool Archived { get; init; }
    public bool Removed { get; init; }
    public BoardCardAutoMove? AutoMove { get; init; }
    public string? Agent { get; init; }
    public string? Notes { get; init; }
    public string? Priority { get; init; }
    public string? Due { get; init; }
    public string? Labels { get; init; }
    public ColumnSequence? ColumnRun { get; init; }

    /// <inheritdoc />
    public override string ToString() => "BoardCardRow(hidden)";
}
