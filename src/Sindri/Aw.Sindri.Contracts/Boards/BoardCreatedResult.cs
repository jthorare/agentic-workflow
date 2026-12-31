namespace Aw.Sindri.Contracts.Boards;

/// <summary>The answer of POST /sindri/boards.</summary>
/// <param name="Board">The created board row, when returned.</param>
/// <param name="Accepted">The ledger sequence for read-your-writes, when returned.</param>
public sealed record BoardCreatedResult(BoardRowView? Board = null, BoardAcceptedView? Accepted = null);
