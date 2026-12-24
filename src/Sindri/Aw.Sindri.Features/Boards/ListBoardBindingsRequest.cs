using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads a board's auto-move setting and its configured column-to-workflow bindings (issue 5524).</summary>
/// <param name="Board">The board id.</param>
internal sealed record ListBoardBindingsRequest(string Board) : IQuery<ListBoardBindingsResponse>;
