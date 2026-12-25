using Aw.Context.Core.Sources;

namespace Aw.Context.Core.Linear;

/// <summary>One Linear project milestone and its issues, read live with the read key (issue 6110).</summary>
public sealed record LinearMilestoneView(ExternalId Id, string Name, string ProjectName, IReadOnlyList<LinearMilestoneIssue> Issues, string? TargetDate = null)
{
    /// <summary>The owning project's page in Linear, or null.</summary>
    public string? ProjectUrl { get; init; }

    /// <summary>True when Linear has more issues in the milestone than the one read took.</summary>
    public bool HasMoreIssues { get; init; }
}
