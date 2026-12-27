using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>The skills a column of a board can run: the names the save accepts.</summary>
/// <param name="Board">The board id.</param>
/// <param name="Repo">The board's 'owner/name', or null.</param>
/// <param name="CheckedOut">False when this computer has no checkout of it: the list then holds only the person's own skills, and a save checks no name.</param>
/// <param name="Skills">The skills, by name.</param>
internal sealed record ListBoardSkillsResponse(BoardId Board, string? Repo, bool CheckedOut, IReadOnlyList<AgentSkill> Skills);
