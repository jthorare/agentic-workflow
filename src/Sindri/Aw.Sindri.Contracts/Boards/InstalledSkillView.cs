namespace Aw.Sindri.Contracts.Boards;

/// <summary>One skill to choose: its name and one-line description.</summary>
public sealed record InstalledSkillView(string Name, string? Description = null, IReadOnlyList<string>? Aliases = null);
