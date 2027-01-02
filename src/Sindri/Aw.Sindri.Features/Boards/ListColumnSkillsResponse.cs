using Aw.Sindri.Core.SkillCatalog;

namespace Aw.Sindri.Features.Boards;

/// <summary>The installed skills, and the repo whose own skills are among them.</summary>
/// <param name="Skills">The names to type with their descriptions, sorted by name; no file paths.</param>
/// <param name="Repo">The board's repo when its checkout was read, else null: then only the user's skills and plugins are listed.</param>
/// <param name="NoCopy">The board names a repo that has no checkout on this computer.</param>
internal sealed record ListColumnSkillsResponse(IReadOnlyList<InstalledSkill> Skills, string? Repo, bool NoCopy);
