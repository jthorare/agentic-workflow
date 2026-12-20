using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>What one Rex Wall sync leaves in the ledger: the board, the result code, the pane counts and the native windows it moved out of other sessions (issue 5537).</summary>
/// <param name="Target">The board.</param>
/// <param name="Code">The result code.</param>
/// <param name="TiledCount">How many panes were tiled.</param>
/// <param name="ExternalCount">How many Rex blocks were left where they are.</param>
/// <param name="Moved">The windows that moved, each with where it came from; null for none.</param>
internal sealed record WallAuditEntry(string Target, string Code, int TiledCount, int ExternalCount, IReadOnlyList<RexWallMove>? Moved = null);
