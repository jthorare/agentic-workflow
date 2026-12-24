using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Turn a card's hands-off flag on or off (POST /sindri/board-cards/hands-off, 'sindri board card hands-off'; boards spec REQ-9): desk class, the owner's. On takes the card out of
/// automation and cancels its automated runs in flight; while it is on, a workflow start bound to the card and an automated move are refused with SND-BOARD-003.
/// </summary>
/// <param name="Card">The card's id.</param>
/// <param name="On">True turns hands-off on, false turns it off.</param>
/// <param name="Version">The card version the caller saw; a card that moved on is SND-CARD-409. Null skips the check.</param>
internal sealed record SetBoardCardHandsOffRequest(string Card, bool On, long? Version = null) : ICommand<BoardCardHandsOffResponse>;
