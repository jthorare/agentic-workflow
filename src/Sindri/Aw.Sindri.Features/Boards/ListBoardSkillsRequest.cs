using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Asks which skills a column of a board can run.</summary>
/// <param name="Board">The board id.</param>
internal sealed record ListBoardSkillsRequest(string Board) : IQuery<ListBoardSkillsResponse>;
