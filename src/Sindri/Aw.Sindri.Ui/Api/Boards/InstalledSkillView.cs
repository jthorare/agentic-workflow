namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>One skill to choose: its name and one-line description.</summary>
internal sealed record InstalledSkillView(string Name, string? Description = null, IReadOnlyList<string>? Aliases = null);
