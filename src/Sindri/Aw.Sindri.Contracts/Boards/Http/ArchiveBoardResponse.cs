namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>The board after archiving or restoring, plus the ledger sequence that recorded it (0 when already in that state).</summary>
/// <param name="Board">The updated board row.</param>
/// <param name="Sequence">The ledger sequence that recorded 'board.archived', or 0 when unchanged.</param>
public sealed record ArchiveBoardResponse(BoardRow Board, long Sequence);
