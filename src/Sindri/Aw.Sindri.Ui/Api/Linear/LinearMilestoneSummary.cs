namespace Aw.Sindri.Ui.Api.Linear;

/// <summary>A Linear milestone summary from GET /sindri/linear/milestones/{milestone} (issue 6110).</summary>
internal sealed record LinearMilestoneSummary(string Key, string Name, string Project, string? Url = null, string? TargetDate = null);
