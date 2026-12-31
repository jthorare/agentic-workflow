namespace Aw.Sindri.Contracts.Boards;

/// <summary>The body of POST /sindri/board-cards/archive.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Archived">True to remove it from its board, false to restore it.</param>
/// <param name="Version">The card's version, or null.</param>
public sealed record SetBoardCardArchivedBody(string Card, bool Archived, long? Version = null);
