namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What a Rex Wall restore did (issue 5537).</summary>
/// <param name="Board">The board.</param>
/// <param name="Restored">Block ids now back in their original session.</param>
/// <param name="Failed">One line per block that could not go back: the block and why.</param>
public sealed record RestoreRexWallResponse(string Board, IReadOnlyList<string> Restored, IReadOnlyList<string> Failed);
