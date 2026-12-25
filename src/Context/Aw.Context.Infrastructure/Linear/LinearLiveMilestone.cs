namespace Aw.Context.Infrastructure.Linear;

internal sealed record LinearLiveMilestone(string Id, string Name, string? TargetDate = null, LinearLiveProject? Project = null, LinearConnection<LinearLiveMilestoneIssue>? Issues = null);
