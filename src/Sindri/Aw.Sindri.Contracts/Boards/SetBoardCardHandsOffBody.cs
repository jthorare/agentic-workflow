namespace Aw.Sindri.Contracts.Boards;

/// <summary>The body of POST /sindri/board-cards/hands-off: sets a card's hands-off flag.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="On">True to turn hands-off on, false to turn it off.</param>
/// <param name="Version">The card's version for optimistic concurrency, or null.</param>
public sealed record SetBoardCardHandsOffBody(string Card, bool On, long? Version = null);
