namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>One skill of a column's rule.</summary>
internal sealed record ColumnSkillView(string Skill, string? Input = null, string? Output = null);

/// <summary>One skill to choose: its name and one-line description.</summary>
internal sealed record InstalledSkillView(string Name, string? Description = null);

/// <summary>GET /sindri/boards/{board}/skills: what can be chosen for a column.</summary>
internal sealed record ColumnSkillChoicesView(IReadOnlyList<InstalledSkillView>? Skills, string? Repo = null);
