namespace Aw.Sindri.Core.SkillCatalog;

/// <summary>A skill a person can type, as its file says.</summary>
/// <param name="Name">What is typed after '/'.</param>
/// <param name="Description">Its one-line description; empty when the file has none on one line.</param>
/// <param name="Aliases">The other names it runs under: its folder, or a plugin's skill without the plugin's part.</param>
public sealed record InstalledSkill(string Name, string Description, IReadOnlyList<string>? Aliases = null);
