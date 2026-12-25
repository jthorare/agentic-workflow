using Aw.Sindri.Core.Missions;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Read-only live view of a Linear project milestone and its issues (issue 6110).</summary>
internal sealed record LinearMilestoneResponse(MissionMilestone Milestone, IReadOnlyList<MissionStageIssue> Issues, bool HasMoreIssues = false);
