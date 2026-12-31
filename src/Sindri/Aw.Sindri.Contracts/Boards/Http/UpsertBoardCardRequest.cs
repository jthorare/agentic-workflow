namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>
/// Add a card to a board, or update the card the same work already has (POST /sindri/board-cards, 'sindri board card add'; issue 5247): desk class, the owner's (an agent session
/// is refused). The card's id comes from the board and the work's identity, so sending the same work twice gives one card.
/// </summary>
/// <param name="Board">The board's id.</param>
/// <param name="Title">The card's title: 1 to 300 characters on one line.</param>
/// <param name="LinearIssue">The Linear issue's immutable id (its uuid, or 'linear:issue/&lt;uuid&gt;'), never its key; null for work with no ticket.</param>
/// <param name="IssueKey">The issue key to show ('AW-12'); it may change later without moving the card. Null keeps the key the card has.</param>
/// <param name="Workspace">The Linear workspace, for display, or null.</param>
/// <param name="LocalKey">For work with no ticket: the caller's key for it, sent again on a retry. Null makes a new card for this call.</param>
/// <param name="Column">The column of a new card; null is the board's first. A card that exists keeps its column.</param>
/// <param name="PrimaryPr">Optional primary PR ('owner/name#42') to bind on the same call; checked for conflicts before the card is written.</param>
public sealed record UpsertBoardCardRequest(
    string Board,
    string Title,
    string? LinearIssue = null,
    string? IssueKey = null,
    string? Workspace = null,
    string? LocalKey = null,
    string? Column = null,
    string? PrimaryPr = null)
{
    /// <summary>
    /// True when the title is what a person typed into a board's add box: a title that is only an issue key or an issue link then makes the card of that issue, with
    /// its title and key (issue 5952). Any other title is a plain title. It applies when the request names no Linear issue, key, local key or PR.
    /// </summary>
    public bool TitleMayNameIssue { get; init; }

    /// <inheritdoc />
    public override string ToString() => "UpsertBoardCardRequest(hidden)";
}
