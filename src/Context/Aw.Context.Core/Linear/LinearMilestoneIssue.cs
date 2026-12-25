namespace Aw.Context.Core.Linear;

/// <summary>One Linear issue in a project milestone (issue 6110).</summary>
public sealed record LinearMilestoneIssue(LinearIssueKey Key, string Title, string StateName, string? StateType = null);
