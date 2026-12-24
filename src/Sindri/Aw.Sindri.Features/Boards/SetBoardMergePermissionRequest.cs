using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>Sets whether Sindri may merge a board's pull requests on its own. The owner's only.</summary>
/// <param name="Board">The board.</param>
/// <param name="Permission">'ask' or 'alone'.</param>
public sealed record SetBoardMergePermissionRequest(string Board, BoardMergeRule Permission) : ICommand<SetBoardMergePermissionResponse>;
