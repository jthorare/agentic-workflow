namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The body of POST /sindri/board-cards/link: links a card to a reference of a kind.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Kind">'pr' for a pull request, 'evidence' for an issue URL.</param>
/// <param name="Reference">'owner/name#42' for a pull request, the URL for evidence.</param>
/// <param name="Primary">True makes the pull request the one the card draws.</param>
internal sealed record LinkBoardCardBody(string Card, string Kind, string Reference, bool Primary = false);
