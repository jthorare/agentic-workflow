namespace Aw.Sindri.Contracts.Boards;

/// <summary>The body of POST /sindri/board-cards/move: moves a card to another column.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Column">The target column name.</param>
/// <param name="Version">The card's version for optimistic concurrency, or null.</param>
public sealed record MoveBoardCardBody(string Card, string Column, long? Version = null);
