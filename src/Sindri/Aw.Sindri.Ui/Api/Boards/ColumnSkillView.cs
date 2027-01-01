namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>One skill of a column's rule.</summary>
internal sealed record ColumnSkillView(string Skill, string? Input = null, string? Output = null, string? Args = null);
