namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>GET /sindri/boards/{board}/skills: what can be chosen for a column.</summary>
internal sealed record ColumnSkillChoicesView(IReadOnlyList<InstalledSkillView>? Skills, string? Repo = null, bool NoCopy = false);
