using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>A board's merge permission after the change.</summary>
/// <param name="Board">The board.</param>
/// <param name="Permission">The permission now.</param>
public sealed record SetBoardMergePermissionResponse(string Board, BoardMergeRule Permission);
