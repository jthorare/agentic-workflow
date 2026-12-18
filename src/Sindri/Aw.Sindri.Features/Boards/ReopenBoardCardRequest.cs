using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reopen a card (POST /sindri/board-cards/reopen, 'sindri board card reopen'; issue 5247): desk class, the owner's. The same card comes back with the reason on it.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Reason">Why, 1 to 300 characters on one line.</param>
/// <param name="RevertPr">The PR that reverted the card's fix ('owner/name#42'), or null. The card is linked to it, and the same revert reopens the card once.</param>
/// <param name="Version">The card version the caller saw; a card that moved on is SND-CARD-409. Null skips the check.</param>
public sealed record ReopenBoardCardRequest(string Card, string Reason, string? RevertPr = null, long? Version = null) : ICommand<BoardCardResponse>;
