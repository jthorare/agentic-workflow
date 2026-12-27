using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>The skills a column of the board can be given.</summary>
/// <param name="Board">The board's id.</param>
internal sealed record ListColumnSkillsRequest(string Board);

/// <summary>The installed skills, and the repo whose own skills are among them.</summary>
/// <param name="Skills">The names to type with their descriptions, sorted by name; no file paths.</param>
/// <param name="Repo">The board's repo when its checkout was read, else null: then only the user's skills and plugins are listed.</param>
internal sealed record ListColumnSkillsResponse(IReadOnlyList<InstalledSkill> Skills, string? Repo);
