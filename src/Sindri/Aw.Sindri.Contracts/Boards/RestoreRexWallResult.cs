namespace Aw.Sindri.Contracts.Boards;

/// <summary>Response of POST /sindri/boards/{board}/wall/restore (issue 5537).</summary>
/// <param name="Board">The board whose Wall moves were undone.</param>
/// <param name="Restored">Block ids now back in their original Rex session.</param>
/// <param name="Failed">One line per block that stayed in the wall: the block and why.</param>
public sealed record RestoreRexWallResult(string Board, IReadOnlyList<string>? Restored = null, IReadOnlyList<string>? Failed = null);
