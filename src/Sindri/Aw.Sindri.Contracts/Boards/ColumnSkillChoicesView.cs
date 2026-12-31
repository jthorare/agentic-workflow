namespace Aw.Sindri.Contracts.Boards;

/// <summary>GET /sindri/boards/{board}/skills: what can be chosen for a column.</summary>
public sealed record ColumnSkillChoicesView(IReadOnlyList<InstalledSkillView>? Skills, string? Repo = null, bool NoCopy = false);
