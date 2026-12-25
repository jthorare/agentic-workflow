namespace Aw.Sindri.Ui.Api.Linear;

/// <summary>GET /sindri/linear/milestones/{milestone}: one Linear milestone and its issues (issue 6110).</summary>
internal sealed record LinearMilestoneData(LinearMilestoneSummary Milestone, IReadOnlyList<LinearMilestoneIssueView> Issues, bool HasMoreIssues = false);
