namespace Aw.Sindri.Contracts.Boards;

/// <summary>One skill of a column's rule.</summary>
public sealed record ColumnSkillView(string Skill, string? Input = null, string? Output = null, string? Args = null);
