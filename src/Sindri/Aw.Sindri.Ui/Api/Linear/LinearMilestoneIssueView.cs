namespace Aw.Sindri.Ui.Api.Linear;

/// <summary>One Linear issue in a milestone (issue 6110).</summary>
internal sealed record LinearMilestoneIssueView(string Key, string Title, string State, string? StateType = null, bool Drifted = false);
