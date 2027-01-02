namespace Aw.Sindri.Contracts.Boards;

/// <summary>The body of POST /sindri/board-cards/link: links a card to a reference of a kind.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Kind">'pr' for a pull request, 'branch' for a branch, 'evidence' for an issue URL.</param>
/// <param name="Reference">'owner/name#42' for a pull request, 'owner/name:branch' for a branch, the URL for evidence.</param>
/// <param name="Primary">True makes the pull request the one the card draws.</param>
/// <param name="Version">The card version the app shows; Sindri refuses with SND-CARD-409 when the card has moved on. Null skips the check.</param>
public sealed record LinkBoardCardBody(string Card, string Kind, string Reference, bool Primary = false, long? Version = null);
