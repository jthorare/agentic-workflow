using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>The skills a column of the board can be given.</summary>
/// <param name="Board">The board's id.</param>
internal sealed record ListColumnSkillsRequest(string Board) : IQuery<ListColumnSkillsResponse>;
