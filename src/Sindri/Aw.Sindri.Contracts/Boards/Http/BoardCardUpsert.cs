using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What ‘IBoardCards.Upsert’ writes.</summary>
/// <param name="Board">The board.</param>
/// <param name="Source">What the card stands for (‘BoardCardIds.Linear’, ‘BoardCardIds.Local’): the card's id comes from it.</param>
/// <param name="Title">The title.</param>
/// <param name="IssueKey">The issue key to show ('AW-12'); null keeps the key an existing card has.</param>
/// <param name="Column">The column of a new card; null is the board's first. Ignored for a card that exists.</param>
/// <param name="Synced">True for the assigned-to-me sync, the only writer that may add a card to such a board.</param>
/// <param name="PrimaryPr">Optional primary PR ('owner/name#42') to bind on the same call; checked for conflicts before the card is written.</param>
public sealed record BoardCardUpsert(
    BoardId Board,
    BoardCardSource Source,
    string Title,
    string? IssueKey = null,
    string? Column = null,
    string? PrimaryPr = null,
    bool Synced = false)
{
    /// <inheritdoc />
    public override string ToString() => "BoardCardUpsert(hidden)";
}
