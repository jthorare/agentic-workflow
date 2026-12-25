namespace Aw.Context.Infrastructure.Linear;

internal sealed record LinearLiveMilestoneIssue(string Id, string Identifier, string Title, LinearState? State = null, LinearTeam? Team = null);
