using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads what every card of a board proved.</summary>
/// <param name="Board">The board.</param>
public sealed record GetBoardOutcomesRequest(string Board) : IQuery<GetBoardOutcomesResponse>;
