namespace Aw.Sindri.Contracts.Boards;

/// <summary>The body of POST /sindri/board-cards: adds a card to a board or promotes a PR-only card into a stored card.</summary>
/// <param name="Board">The board's id.</param>
/// <param name="Title">The card's title.</param>
/// <param name="Column">The column to place it in, or null for the board's first column.</param>
/// <param name="LocalKey">Optional stable caller key for idempotent local card creation (e.g. 'pr:owner/name#42').</param>
/// <param name="PrimaryPr">Optional primary PR ('owner/name#42') to bind on the same call.</param>
/// <param name="TitleMayNameIssue">True for the add box: a title that is only an issue key or link makes that issue's card.</param>
public sealed record AddBoardCardBody(
    string Board,
    string Title,
    string? Column = null,
    string? LocalKey = null,
    string? PrimaryPr = null,
    bool TitleMayNameIssue = false)
{
    /// <inheritdoc />
    public override string ToString() => "AddBoardCardBody(hidden)";
}
